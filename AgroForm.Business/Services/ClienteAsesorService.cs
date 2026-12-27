using System.Net.Mail;
using System.Text.RegularExpressions;
using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Cartera de clientes/productores del asesor dentro de la licencia activa.
    /// Todas las consultas parten del query filter de tenancy; la licencia y la
    /// auditoría las completa el servidor. La baja es lógica (Activo = false).
    /// </summary>
    public class ClienteAsesorService : ServiceBase<ClienteAsesor>, IClienteAsesorService
    {
        public const int MaxNombre = 200;
        public const int MaxCUIT = 20;
        public const int MaxContacto = 200;
        public const int MaxEmail = 200;
        public const int MaxTelefono = 50;
        public const int MaxObservacion = 1000;

        private static readonly Regex RegexCuit = new("^[0-9-]+$", RegexOptions.Compiled);

        public ClienteAsesorService(
            IUnitOfWork unitOfWork,
            ILogger<ServiceBase<ClienteAsesor>> logger,
            IUserContext userContext)
            : base(unitOfWork, logger, userContext)
        {
        }

        public override IQueryable<ClienteAsesor> GetQuery()
            => AlcanceClienteAsesor.FiltrarClientes(base.GetQuery(), _userContext);

        public override async Task<OperationResult<ClienteAsesor>> CreateAsync(ClienteAsesor entity)
        {
            if (AlcanceClienteAsesor.EsUsuarioAcotado(_userContext))
                return AlcanceClienteAsesor.FalloEscritura<ClienteAsesor>();

            if (entity == null)
                return OperationResult<ClienteAsesor>.Failure("El cliente es inválido.", "VALIDATION_ERROR");

            Normalizar(entity);
            entity.Id = 0;

            try
            {
                var validacion = await ValidateAsync(entity);
                if (!validacion.Success)
                    return OperationResult<ClienteAsesor>.Failure(
                        validacion.ErrorMessage,
                        string.IsNullOrEmpty(validacion.ErrorCode) ? "VALIDATION_ERROR" : validacion.ErrorCode);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al validar el alta del cliente del asesor");
                return OperationResult<ClienteAsesor>.Failure("No se pudo guardar el cliente.", "DATABASE_ERROR");
            }

            return await base.CreateAsync(entity);
        }

        public override async Task<OperationResult<ClienteAsesor>> UpdateAsync(ClienteAsesor entity)
        {
            if (AlcanceClienteAsesor.EsUsuarioAcotado(_userContext))
                return AlcanceClienteAsesor.FalloEscritura<ClienteAsesor>();

            if (entity == null)
                return OperationResult<ClienteAsesor>.Failure("El cliente es inválido.", "VALIDATION_ERROR");

            Normalizar(entity);

            try
            {
                var validacion = await ValidateAsync(entity);
                if (!validacion.Success)
                    return OperationResult<ClienteAsesor>.Failure(
                        validacion.ErrorMessage,
                        string.IsNullOrEmpty(validacion.ErrorCode) ? "VALIDATION_ERROR" : validacion.ErrorCode);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al validar la actualización del cliente del asesor con ID {Id}", entity.Id);
                return OperationResult<ClienteAsesor>.Failure("No se pudo actualizar el cliente.", "DATABASE_ERROR");
            }

            return await base.UpdateAsync(entity);
        }

        /// <summary>
        /// Baja lógica: el cliente queda inactivo y conserva su historial y la
        /// asignación de campos. Un cliente de otra licencia se comporta como inexistente.
        /// </summary>
        public override async Task<OperationResult> DeleteAsync(int id)
        {
            if (AlcanceClienteAsesor.EsUsuarioAcotado(_userContext))
                return AlcanceClienteAsesor.FalloEscritura();

            try
            {
                var entity = await GetQuery().FirstOrDefaultAsync(c => c.Id == id);
                if (entity == null)
                    return OperationResult.Failure("El cliente que intenta dar de baja no existe.", "NOT_FOUND");

                if (!entity.Activo)
                    return OperationResult.SuccessResult();

                entity.Activo = false;
                var result = await _unitOfWork.SaveAsync();
                return result > 0
                    ? OperationResult.SuccessResult()
                    : OperationResult.Failure("No se pudo dar de baja el cliente.", "SAVE_FAILED");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al dar de baja el cliente con ID {Id}", id);
                return OperationResult.Failure("No se pudo dar de baja el cliente.", "DATABASE_ERROR");
            }
        }

        public override async Task<OperationResult> ValidateAsync(ClienteAsesor entity)
        {
            if (entity == null)
                return OperationResult.Failure("El cliente es inválido.", "VALIDATION_ERROR");

            var nombre = (entity.Nombre ?? string.Empty).Trim();
            if (nombre.Length == 0)
                return OperationResult.Failure("El nombre del cliente es obligatorio.", "VALIDATION_ERROR");

            if (nombre.Length > MaxNombre)
                return OperationResult.Failure($"El nombre del cliente no puede superar los {MaxNombre} caracteres.", "VALIDATION_ERROR");

            if (nombre.Any(char.IsControl))
                return OperationResult.Failure("El nombre del cliente contiene caracteres inválidos.", "VALIDATION_ERROR");

            if (entity.CUIT != null)
            {
                var cuit = entity.CUIT.Trim();
                if (cuit.Length > MaxCUIT)
                    return OperationResult.Failure($"El CUIT no puede superar los {MaxCUIT} caracteres.", "VALIDATION_ERROR");

                if (!RegexCuit.IsMatch(cuit))
                    return OperationResult.Failure("El CUIT solo puede contener números y guiones.", "VALIDATION_ERROR");
            }

            if (entity.Contacto != null)
            {
                var contacto = entity.Contacto.Trim();
                if (contacto.Length > MaxContacto)
                    return OperationResult.Failure($"El contacto no puede superar los {MaxContacto} caracteres.", "VALIDATION_ERROR");

                if (contacto.Any(char.IsControl))
                    return OperationResult.Failure("El contacto contiene caracteres inválidos.", "VALIDATION_ERROR");
            }

            if (entity.Email != null)
            {
                var email = entity.Email.Trim();
                if (email.Length > MaxEmail || !EsEmailValido(email))
                    return OperationResult.Failure("Ingresá un email válido.", "VALIDATION_ERROR");
            }

            if (entity.Telefono != null)
            {
                var telefono = entity.Telefono.Trim();
                if (telefono.Length > MaxTelefono || telefono.Any(char.IsControl))
                    return OperationResult.Failure($"El teléfono no es válido (máximo {MaxTelefono} caracteres).", "VALIDATION_ERROR");
            }

            if (entity.Observacion != null && entity.Observacion.Trim().Length > MaxObservacion)
                return OperationResult.Failure($"La observación no puede superar los {MaxObservacion} caracteres.", "VALIDATION_ERROR");

            // Decisión de negocio: no se permiten dos clientes activos con el mismo
            // nombre (comparación sin distinguir mayúsculas) dentro de la licencia.
            if (entity.Activo)
            {
                var otrosNombres = await GetQuery()
                    .AsNoTracking()
                    .Where(c => c.Activo && c.Id != entity.Id)
                    .Select(c => c.Nombre)
                    .ToListAsync();

                if (otrosNombres.Any(n => string.Equals(n, nombre, StringComparison.OrdinalIgnoreCase)))
                    return OperationResult.Failure("Ya existe un cliente activo con ese nombre.", "VALIDATION_ERROR");
            }

            return OperationResult.SuccessResult();
        }

        public async Task<OperationResult<List<ClienteAsesorDto>>> ListarAsync(bool? activo = null)
        {
            try
            {
                var query = GetQuery().AsNoTracking();
                if (activo.HasValue)
                    query = query.Where(c => c.Activo == activo.Value);

                var clientes = await query.OrderBy(c => c.Nombre).ToListAsync();
                var campos = await AlcanceClienteAsesor.FiltrarCampos(
                        _unitOfWork.Repository<Campo>().Query().AsNoTracking(), _userContext)
                    .Where(c => c.IdClienteAsesor != null)
                    .ToListAsync();

                var porCliente = campos
                    .GroupBy(c => c.IdClienteAsesor!.Value)
                    .ToDictionary(g => g.Key, g => g.ToList());

                var resultado = clientes
                    .Select(c => MapearDto(c, porCliente.TryGetValue(c.Id, out var asignados) ? asignados : new List<Campo>()))
                    .ToList();

                return OperationResult<List<ClienteAsesorDto>>.SuccessResult(resultado);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar los clientes del asesor");
                return OperationResult<List<ClienteAsesorDto>>.Failure("No se pudieron obtener los clientes.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<ClienteAsesorDto>> ObtenerAsync(int id)
        {
            try
            {
                var cliente = await GetQuery().AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);
                if (cliente == null)
                    return OperationResult<ClienteAsesorDto>.Failure("No se encontró el cliente.", "NOT_FOUND");

                var campos = await _unitOfWork.Repository<Campo>().Query()
                    .AsNoTracking()
                    .Where(c => c.IdClienteAsesor == id)
                    .OrderBy(c => c.Nombre)
                    .ToListAsync();

                return OperationResult<ClienteAsesorDto>.SuccessResult(MapearDto(cliente, campos));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener el cliente del asesor con ID {Id}", id);
                return OperationResult<ClienteAsesorDto>.Failure("No se pudo obtener el cliente.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<List<CampoAsignadoDto>>> ObtenerCamposDisponiblesAsync()
        {
            try
            {
                var campos = await AlcanceClienteAsesor.FiltrarCampos(
                        _unitOfWork.Repository<Campo>().Query().AsNoTracking(), _userContext)
                    .OrderBy(c => c.Nombre)
                    .ToListAsync();

                var resultado = campos
                    .Select(c => new CampoAsignadoDto
                    {
                        Id = c.Id,
                        Nombre = c.Nombre,
                        SuperficieHectareas = c.SuperficieHectareas
                    })
                    .ToList();

                return OperationResult<List<CampoAsignadoDto>>.SuccessResult(resultado);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener los campos disponibles de la licencia");
                return OperationResult<List<CampoAsignadoDto>>.Failure("No se pudieron obtener los campos.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<ClienteAsesorDto>> AsignarCampoAsync(int idCliente, int idCampo)
        {
            if (AlcanceClienteAsesor.EsUsuarioAcotado(_userContext))
                return AlcanceClienteAsesor.FalloEscritura<ClienteAsesorDto>();

            if (idCliente <= 0 || idCampo <= 0)
                return OperationResult<ClienteAsesorDto>.Failure("El cliente y el campo son obligatorios.", "VALIDATION_ERROR");

            try
            {
                var cliente = await GetQuery().AsNoTracking().FirstOrDefaultAsync(c => c.Id == idCliente);
                if (cliente == null)
                    return OperationResult<ClienteAsesorDto>.Failure("No se encontró el cliente.", "NOT_FOUND");

                var campo = await _unitOfWork.Repository<Campo>().Query()
                    .FirstOrDefaultAsync(c => c.Id == idCampo);
                if (campo == null)
                    return OperationResult<ClienteAsesorDto>.Failure("No se encontró el campo o no pertenece a su licencia.", "NOT_FOUND");

                if (campo.IdClienteAsesor != idCliente)
                {
                    campo.IdClienteAsesor = idCliente;
                    await _unitOfWork.SaveAsync();
                }

                var dto = await ConstruirDtoAsync(cliente);
                return OperationResult<ClienteAsesorDto>.SuccessResult(dto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al asignar el campo {IdCampo} al cliente {IdCliente}", idCampo, idCliente);
                return OperationResult<ClienteAsesorDto>.Failure("No se pudo asignar el campo al cliente.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<ClienteAsesorDto>> QuitarCampoAsync(int idCliente, int idCampo)
        {
            if (AlcanceClienteAsesor.EsUsuarioAcotado(_userContext))
                return AlcanceClienteAsesor.FalloEscritura<ClienteAsesorDto>();

            if (idCliente <= 0 || idCampo <= 0)
                return OperationResult<ClienteAsesorDto>.Failure("El cliente y el campo son obligatorios.", "VALIDATION_ERROR");

            try
            {
                var cliente = await GetQuery().AsNoTracking().FirstOrDefaultAsync(c => c.Id == idCliente);
                if (cliente == null)
                    return OperationResult<ClienteAsesorDto>.Failure("No se encontró el cliente.", "NOT_FOUND");

                var campo = await _unitOfWork.Repository<Campo>().Query()
                    .FirstOrDefaultAsync(c => c.Id == idCampo);
                if (campo == null)
                    return OperationResult<ClienteAsesorDto>.Failure("No se encontró el campo o no pertenece a su licencia.", "NOT_FOUND");

                if (campo.IdClienteAsesor.HasValue && campo.IdClienteAsesor.Value != idCliente)
                    return OperationResult<ClienteAsesorDto>.Failure("El campo no está asignado a este cliente.", "VALIDATION_ERROR");

                if (campo.IdClienteAsesor.HasValue)
                {
                    campo.IdClienteAsesor = null;
                    await _unitOfWork.SaveAsync();
                }

                var dto = await ConstruirDtoAsync(cliente);
                return OperationResult<ClienteAsesorDto>.SuccessResult(dto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al quitar el campo {IdCampo} del cliente {IdCliente}", idCampo, idCliente);
                return OperationResult<ClienteAsesorDto>.Failure("No se pudo quitar el campo del cliente.", "DATABASE_ERROR");
            }
        }

        private async Task<ClienteAsesorDto> ConstruirDtoAsync(ClienteAsesor cliente)
        {
            var campos = await _unitOfWork.Repository<Campo>().Query()
                .AsNoTracking()
                .Where(c => c.IdClienteAsesor == cliente.Id)
                .OrderBy(c => c.Nombre)
                .ToListAsync();

            return MapearDto(cliente, campos);
        }

        private static ClienteAsesorDto MapearDto(ClienteAsesor cliente, IReadOnlyCollection<Campo> campos)
        {
            return new ClienteAsesorDto
            {
                Id = cliente.Id,
                Nombre = cliente.Nombre,
                CUIT = cliente.CUIT,
                Contacto = cliente.Contacto,
                Email = cliente.Email,
                Telefono = cliente.Telefono,
                Activo = cliente.Activo,
                Observacion = cliente.Observacion,
                CantidadCampos = campos.Count,
                SuperficieTotalHectareas = campos.Any(c => c.SuperficieHectareas.HasValue)
                    ? campos.Sum(c => c.SuperficieHectareas ?? 0m)
                    : null,
                Campos = campos
                    .OrderBy(c => c.Nombre)
                    .Select(c => new CampoAsignadoDto
                    {
                        Id = c.Id,
                        Nombre = c.Nombre,
                        SuperficieHectareas = c.SuperficieHectareas
                    })
                    .ToList()
            };
        }

        private static void Normalizar(ClienteAsesor entity)
        {
            entity.Nombre = (entity.Nombre ?? string.Empty).Trim();
            entity.CUIT = LimpiarOpcional(entity.CUIT);
            entity.Contacto = LimpiarOpcional(entity.Contacto);
            entity.Email = LimpiarOpcional(entity.Email);
            entity.Telefono = LimpiarOpcional(entity.Telefono);
            entity.Observacion = LimpiarOpcional(entity.Observacion);
        }

        private static string? LimpiarOpcional(string? valor)
            => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

        private static bool EsEmailValido(string email)
            => !email.Any(char.IsWhiteSpace)
               && MailAddress.TryCreate(email, out var direccion)
               && string.Equals(direccion.Address, email, StringComparison.OrdinalIgnoreCase)
               && direccion.Host.Contains('.')
               && !direccion.Host.StartsWith('.')
               && !direccion.Host.EndsWith('.')
               && !direccion.Host.Contains("..");
    }
}
