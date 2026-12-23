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
            if (entity?.IdPlan.HasValue == true)
            {
                var plan = await _unitOfWork.Repository<PlanLicencia>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.Id == entity.IdPlan.Value && p.Activo);
                if (plan == null)
                    return OperationResult<Licencia>.Failure("El plan seleccionado no existe o está inactivo.", "VALIDATION_ERROR");
                entity.EsPlanGratuito = string.Equals(plan.Codigo, PlanLicencia.CodigoGratuito, StringComparison.OrdinalIgnoreCase);
                if (entity.EsPrueba && !entity.FechaFinPrueba.HasValue && plan.DiasPrueba > 0)
                    entity.FechaFinPrueba = TimeHelper.GetArgentinaTime().AddDays(plan.DiasPrueba);
            }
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

            PlanLicencia? planCambio = null;
            if (entity != null)
            {
                try
                {
                    var existente = await _unitOfWork.Repository<Licencia>().Query()
                        .FirstOrDefaultAsync(l => l.Id == entity.Id);
                    if (existente != null
                        && entity.IdPlan.HasValue
                        && entity.IdPlan != existente.IdPlan)
                    {
                        planCambio = await _unitOfWork.Repository<PlanLicencia>().Query()
                            .AsNoTracking()
                            .FirstOrDefaultAsync(p => p.Id == entity.IdPlan.Value && p.Activo);
                        if (planCambio == null)
                            return OperationResult<Licencia>.Failure(
                                "El plan seleccionado no existe o está inactivo.", "VALIDATION_ERROR");
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error al actualizar el plan de la licencia con ID {Id}", entity.Id);
                    return OperationResult<Licencia>.Failure("No se pudo actualizar el registro.", "DATABASE_ERROR");
                }
            }

            var result = await base.UpdateAsync(entity);
            if (!result.Success || planCambio == null || result.Data == null)
                return result;

            try
            {
                var licencia = result.Data;
                licencia.IdPlan = planCambio.Id;
                licencia.EsPlanGratuito = string.Equals(
                    planCambio.Codigo, PlanLicencia.CodigoGratuito, StringComparison.OrdinalIgnoreCase);
                var ahora = TimeHelper.GetArgentinaTime();
                if (licencia.EsPrueba && !licencia.FechaFinPrueba.HasValue && planCambio.DiasPrueba > 0)
                    licencia.FechaFinPrueba = ahora.AddDays(planCambio.DiasPrueba);
                await _unitOfWork.Repository<AuditoriaAdmin>().AddAsync(new AuditoriaAdmin
                {
                    IdLicenciaAfectada = licencia.Id,
                    Accion = "Plan de licencia cambiado",
                    Detalle = $"Licencia {licencia.Id} asignada al plan {planCambio.Id} ({planCambio.Codigo}) desde edición de licencia.",
                    Usuario = string.IsNullOrWhiteSpace(_userContext.UserName) ? "sistema" : _userContext.UserName,
                    Fecha = ahora
                });
                await _unitOfWork.SaveAsync();
                return result;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al aplicar el cambio de plan de la licencia con ID {Id}", entity.Id);
                return OperationResult<Licencia>.Failure("No se pudo actualizar el registro.", "DATABASE_ERROR");
            }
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

                var planGratuito = await _unitOfWork.Repository<PlanLicencia>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.Codigo == PlanLicencia.CodigoGratuito && p.Activo);
                var planSeleccionado = licencia.IdPlan.HasValue
                    ? await _unitOfWork.Repository<PlanLicencia>().Query()
                        .AsNoTracking()
                        .FirstOrDefaultAsync(p => p.Id == licencia.IdPlan.Value && p.Activo)
                    : null;
                if (licencia.IdPlan.HasValue && planSeleccionado == null)
                    return OperationResult<Licencia>.Failure("El plan seleccionado no existe o está inactivo.", "VALIDATION_ERROR");
                if (!licencia.IdPlan.HasValue && planGratuito != null && licencia.EsPlanGratuito)
                    licencia.IdPlan = planGratuito.Id;
                if (planSeleccionado != null)
                {
                    licencia.EsPlanGratuito = string.Equals(planSeleccionado.Codigo, PlanLicencia.CodigoGratuito, StringComparison.OrdinalIgnoreCase);
                    if (licencia.EsPrueba && !licencia.FechaFinPrueba.HasValue && planSeleccionado.DiasPrueba > 0)
                        licencia.FechaFinPrueba = TimeHelper.GetArgentinaTime().AddDays(planSeleccionado.DiasPrueba);
                }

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
