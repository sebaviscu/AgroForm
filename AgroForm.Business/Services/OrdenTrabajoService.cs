using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Tenancy;
using AgroForm.Model.Unidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Órdenes de trabajo para contratistas/aplicadores. CRUD por licencia con
    /// validación de campaña/campo/lote/producto/depósito, link público con
    /// token CSPRNG almacenado solo como hash SHA-256 y confirmación idempotente
    /// que genera la labor (y el consumo de stock) mediante IActividadService.
    /// </summary>
    public class OrdenTrabajoService : ServiceBase<OrdenTrabajo>, IOrdenTrabajoService
    {
        public const int DiasVigenciaPorDefecto = 15;
        public const int DiasVigenciaMinimo = 1;
        public const int DiasVigenciaMaximo = 365;

        private const int TokenBytes = 32;
        private const int MaxObservaciones = 2000;
        private const int MaxCondicionesTecnicas = 1000;
        private const int MaxObservacionesConfirmacion = 1000;
        private const int MaxProductoTexto = 200;
        private const int MaxUnidad = 30;
        private const int MaxObservacionDetalle = 500;

        private const string MensajeEnlaceNoDisponible = "El enlace no existe o ya no está disponible.";
        private const string MensajeUrlNoConfigurada = "No hay una URL pública configurada para generar el enlace de la orden de trabajo.";
        private const string EstadoEnlaceActivo = "Activo";
        private const string EstadoEnlaceExpirado = "Expirado";
        private const string EstadoEnlaceRevocado = "Revocado";

        private static readonly ConcurrentDictionary<string, SemaphoreSlim> ConfirmacionLocks = new();

        private readonly ITenantScopeAccessor _tenantAccessor;
        private readonly IConfiguration _configuration;
        private readonly IActividadService _actividadService;

        public OrdenTrabajoService(
            IUnitOfWork unitOfWork,
            ILogger<ServiceBase<OrdenTrabajo>> logger,
            IUserContext userContext,
            ITenantScopeAccessor tenantAccessor,
            IConfiguration configuration,
            IActividadService actividadService)
            : base(unitOfWork, logger, userContext)
        {
            _tenantAccessor = tenantAccessor;
            _configuration = configuration;
            _actividadService = actividadService;
        }

        public async Task<OperationResult<List<OrdenTrabajoDto>>> ListarAsync()
        {
            try
            {
                if (!_userContext.IdCampaña.HasValue)
                    return OperationResult<List<OrdenTrabajoDto>>.SuccessResult(new List<OrdenTrabajoDto>());

                var idCampania = _userContext.IdCampaña.Value;
                var ordenes = await GetQuery()
                    .AsNoTracking()
                    .Where(o => o.IdCampania == idCampania)
                    .Include(o => o.Campo)
                    .Include(o => o.Lote)
                    .Include(o => o.Campania)
                    .Include(o => o.Detalles)
                    .OrderByDescending(o => o.FechaPlanificada)
                    .ThenByDescending(o => o.Id)
                    .ToListAsync();

                return OperationResult<List<OrdenTrabajoDto>>.SuccessResult(
                    ordenes.Select(MapearDto).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar órdenes de trabajo");
                return OperationResult<List<OrdenTrabajoDto>>.Failure(
                    "No se pudieron leer las órdenes de trabajo.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<OrdenTrabajoDto>> ObtenerAsync(int id)
        {
            try
            {
                var orden = await CargarOrdenCompletaAsync(id, asNoTracking: true);
                if (orden == null)
                    return OperationResult<OrdenTrabajoDto>.Failure(
                        "No se encontró la orden de trabajo.", "NOT_FOUND");

                return OperationResult<OrdenTrabajoDto>.SuccessResult(MapearDto(orden));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al leer la orden de trabajo {Id}", id);
                return OperationResult<OrdenTrabajoDto>.Failure(
                    "No se pudo leer la orden de trabajo.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<OrdenTrabajoDto>> CrearAsync(OrdenTrabajoInputDto dto)
        {
            if (dto == null)
                return OperationResult<OrdenTrabajoDto>.Failure("La orden de trabajo es inválida.", "VALIDATION_ERROR");

            try
            {
                if (!_userContext.IdCampaña.HasValue)
                    return OperationResult<OrdenTrabajoDto>.Failure(
                        "No hay una campaña activa para crear la orden de trabajo.", "VALIDATION_ERROR");

                var idCampania = _userContext.IdCampaña.Value;
                var campania = await _unitOfWork.Repository<Campania>().Query()
                    .FirstOrDefaultAsync(c => c.Id == idCampania);
                if (campania == null)
                    return OperationResult<OrdenTrabajoDto>.Failure(
                        "La campaña activa no existe o no pertenece a su licencia.", "VALIDATION_ERROR");

                if (EsCampaniaCerrada(campania))
                    return OperationResult<OrdenTrabajoDto>.Failure(
                        "La campaña está finalizada o cancelada; no se pueden crear órdenes de trabajo.",
                        "VALIDATION_ERROR");

                var validacion = await ValidarPayloadAsync(dto, campania.Id);
                if (!validacion.Success)
                    return OperationResult<OrdenTrabajoDto>.Failure(validacion.ErrorMessage, validacion.ErrorCode);

                var orden = new OrdenTrabajo
                {
                    IdCampania = campania.Id,
                    IdCampo = dto.IdCampo,
                    IdLote = dto.IdLote,
                    TipoLabor = dto.TipoLabor,
                    FechaPlanificada = dto.FechaPlanificada,
                    Estado = EstadoOrdenTrabajo.Borrador,
                    Observaciones = NormalizarTexto(dto.Observaciones),
                    IdUsuarioResponsable = _userContext.IdUsuario,
                    CondicionesTecnicas = NormalizarTexto(dto.CondicionesTecnicas),
                    Detalles = (dto.Detalles ?? new List<OrdenTrabajoDetalleDto>())
                        .Where(d => d != null)
                        .Select(CrearDetalle)
                        .ToList()
                };

                await _repository.AddAsync(orden);
                var guardado = await _unitOfWork.SaveAsync();
                if (guardado <= 0)
                    return OperationResult<OrdenTrabajoDto>.Failure(
                        "No se pudo insertar la orden de trabajo.", "SAVE_FAILED");

                var recargada = await CargarOrdenCompletaAsync(orden.Id, asNoTracking: true);
                if (recargada == null)
                    return OperationResult<OrdenTrabajoDto>.Failure(
                        "No se pudo leer la orden de trabajo creada.", "DATABASE_ERROR");

                return OperationResult<OrdenTrabajoDto>.SuccessResult(MapearDto(recargada));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al crear orden de trabajo");
                return OperationResult<OrdenTrabajoDto>.Failure(
                    "No se pudo crear la orden de trabajo.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<OrdenTrabajoDto>> EditarAsync(OrdenTrabajoInputDto dto)
        {
            if (dto == null || dto.Id <= 0)
                return OperationResult<OrdenTrabajoDto>.Failure("La orden de trabajo es inválida.", "VALIDATION_ERROR");

            try
            {
                var resultado = await EfTransactionHelper.ExecuteAsync(_unitOfWork.Context, async () =>
                {
                    var orden = await CargarOrdenCompletaAsync(dto.Id, asNoTracking: false);
                    if (orden == null)
                        return OperationResult.Failure("No se encontró la orden de trabajo.", "NOT_FOUND");

                    if (orden.Estado != EstadoOrdenTrabajo.Borrador && orden.Estado != EstadoOrdenTrabajo.Enviada)
                        return OperationResult.Failure(
                            "Solo se puede editar una orden en estado Borrador o Enviada.", "VALIDATION_ERROR");

                    var campania = await _unitOfWork.Repository<Campania>().Query()
                        .FirstOrDefaultAsync(c => c.Id == orden.IdCampania);
                    if (campania == null)
                        return OperationResult.Failure(
                            "La campaña de la orden no existe o no pertenece a su licencia.", "VALIDATION_ERROR");
                    if (EsCampaniaCerrada(campania))
                        return OperationResult.Failure(
                            "La campaña está finalizada o cancelada; no se puede editar la orden de trabajo.",
                            "VALIDATION_ERROR");

                    var validacion = await ValidarPayloadAsync(dto, campania.Id);
                    if (!validacion.Success)
                        return validacion;

                    orden.IdCampo = dto.IdCampo;
                    orden.IdLote = dto.IdLote;
                    orden.TipoLabor = dto.TipoLabor;
                    orden.FechaPlanificada = dto.FechaPlanificada;
                    orden.Observaciones = NormalizarTexto(dto.Observaciones);
                    orden.CondicionesTecnicas = NormalizarTexto(dto.CondicionesTecnicas);

                    var repoDetalles = _unitOfWork.Repository<OrdenTrabajoDetalle>();
                    var anteriores = orden.Detalles.ToList();
                    if (anteriores.Count > 0)
                    {
                        await repoDetalles.DeleteRangeAsync(anteriores);
                        await _unitOfWork.SaveAsync();
                    }
                    orden.Detalles.Clear();

                    foreach (var detalle in (dto.Detalles ?? new List<OrdenTrabajoDetalleDto>())
                                 .Where(d => d != null))
                    {
                        var nuevo = CrearDetalle(detalle);
                        nuevo.IdOrdenTrabajo = orden.Id;
                        await repoDetalles.AddAsync(nuevo);
                    }

                    var guardado = await _unitOfWork.SaveAsync();
                    if (guardado <= 0)
                        return OperationResult.Failure(
                            "No se pudo actualizar la orden de trabajo.", "SAVE_FAILED");

                    return OperationResult.SuccessResult();
                });

                if (!resultado.Success)
                    return OperationResult<OrdenTrabajoDto>.Failure(resultado.ErrorMessage, resultado.ErrorCode);

                return await ObtenerAsync(dto.Id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al editar la orden de trabajo {Id}", dto.Id);
                return OperationResult<OrdenTrabajoDto>.Failure(
                    "No se pudo actualizar la orden de trabajo.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<OrdenTrabajoDto>> EnviarAsync(int id)
        {
            try
            {
                var orden = await CargarOrdenCompletaAsync(id, asNoTracking: false);
                if (orden == null)
                    return OperationResult<OrdenTrabajoDto>.Failure("No se encontró la orden de trabajo.", "NOT_FOUND");

                if (orden.Estado != EstadoOrdenTrabajo.Borrador)
                    return OperationResult<OrdenTrabajoDto>.Failure(
                        "Solo se puede enviar una orden en estado Borrador.", "VALIDATION_ERROR");

                var campania = await _unitOfWork.Repository<Campania>().Query()
                    .FirstOrDefaultAsync(c => c.Id == orden.IdCampania);
                if (campania == null || EsCampaniaCerrada(campania))
                    return OperationResult<OrdenTrabajoDto>.Failure(
                        "La campaña está finalizada o cancelada; no se puede enviar la orden de trabajo.",
                        "VALIDATION_ERROR");

                orden.Estado = EstadoOrdenTrabajo.Enviada;
                await _unitOfWork.SaveAsync();
                return await ObtenerAsync(id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al enviar la orden de trabajo {Id}", id);
                return OperationResult<OrdenTrabajoDto>.Failure(
                    "No se pudo enviar la orden de trabajo.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<OrdenTrabajoDto>> CancelarAsync(int id)
        {
            try
            {
                var orden = await CargarOrdenCompletaAsync(id, asNoTracking: false);
                if (orden == null)
                    return OperationResult<OrdenTrabajoDto>.Failure("No se encontró la orden de trabajo.", "NOT_FOUND");

                if (orden.Estado != EstadoOrdenTrabajo.Borrador && orden.Estado != EstadoOrdenTrabajo.Enviada)
                    return OperationResult<OrdenTrabajoDto>.Failure(
                        "Solo se puede cancelar una orden en estado Borrador o Enviada.", "VALIDATION_ERROR");

                orden.Estado = EstadoOrdenTrabajo.Cancelada;
                await _unitOfWork.SaveAsync();
                return await ObtenerAsync(id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al cancelar la orden de trabajo {Id}", id);
                return OperationResult<OrdenTrabajoDto>.Failure(
                    "No se pudo cancelar la orden de trabajo.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<OrdenTrabajoDto>> VencerAsync(int id)
        {
            try
            {
                var orden = await CargarOrdenCompletaAsync(id, asNoTracking: false);
                if (orden == null)
                    return OperationResult<OrdenTrabajoDto>.Failure("No se encontró la orden de trabajo.", "NOT_FOUND");

                if (orden.Estado != EstadoOrdenTrabajo.Enviada)
                    return OperationResult<OrdenTrabajoDto>.Failure(
                        "Solo se puede marcar vencida una orden en estado Enviada.", "VALIDATION_ERROR");

                orden.Estado = EstadoOrdenTrabajo.Vencida;
                await _unitOfWork.SaveAsync();
                return await ObtenerAsync(id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al vencer la orden de trabajo {Id}", id);
                return OperationResult<OrdenTrabajoDto>.Failure(
                    "No se pudo marcar vencida la orden de trabajo.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<CrearEnlaceOrdenTrabajoDto>> CrearEnlaceAsync(
            int idOrden,
            bool permiteConfirmar,
            int? diasVigencia)
        {
            try
            {
                var orden = await CargarOrdenCompletaAsync(idOrden, asNoTracking: false);
                if (orden == null)
                    return OperationResult<CrearEnlaceOrdenTrabajoDto>.Failure(
                        "No se encontró la orden de trabajo.", "NOT_FOUND");

                if (orden.Estado == EstadoOrdenTrabajo.Confirmada
                    || orden.Estado == EstadoOrdenTrabajo.Cancelada
                    || orden.Estado == EstadoOrdenTrabajo.Vencida)
                {
                    return OperationResult<CrearEnlaceOrdenTrabajoDto>.Failure(
                        "No se puede crear un enlace para una orden confirmada, cancelada o vencida.",
                        "VALIDATION_ERROR");
                }

                var campania = await _unitOfWork.Repository<Campania>().Query()
                    .FirstOrDefaultAsync(c => c.Id == orden.IdCampania);
                if (campania == null)
                    return OperationResult<CrearEnlaceOrdenTrabajoDto>.Failure(
                        "La campaña de la orden no existe o no pertenece a su licencia.", "VALIDATION_ERROR");
                if (EsCampaniaCerrada(campania))
                    return OperationResult<CrearEnlaceOrdenTrabajoDto>.Failure(
                        "La campaña está finalizada o cancelada; no se puede compartir la orden.",
                        "VALIDATION_ERROR");

                int dias;
                if (diasVigencia.HasValue)
                {
                    if (diasVigencia.Value < DiasVigenciaMinimo || diasVigencia.Value > DiasVigenciaMaximo)
                        return OperationResult<CrearEnlaceOrdenTrabajoDto>.Failure(
                            $"La vigencia del enlace debe estar entre {DiasVigenciaMinimo} y {DiasVigenciaMaximo} días.",
                            "VALIDATION_ERROR");
                    dias = diasVigencia.Value;
                }
                else
                {
                    dias = ObtenerDiasVigenciaConfigurados();
                }

                var baseUrlResult = ResolverBaseUrl();
                if (!baseUrlResult.Success)
                    return OperationResult<CrearEnlaceOrdenTrabajoDto>.Failure(
                        baseUrlResult.ErrorMessage, baseUrlResult.ErrorCode);

                var ahora = TimeHelper.GetArgentinaTime();
                var token = GenerarToken();
                var enlace = new EnlaceOrdenTrabajo
                {
                    IdOrdenTrabajo = orden.Id,
                    TokenHash = HashearToken(token),
                    PermiteConfirmar = permiteConfirmar,
                    FechaExpiracion = ahora.AddDays(dias),
                    Revocado = false
                };

                if (orden.Estado == EstadoOrdenTrabajo.Borrador)
                    orden.Estado = EstadoOrdenTrabajo.Enviada;

                await _unitOfWork.Repository<EnlaceOrdenTrabajo>().AddAsync(enlace);
                await _unitOfWork.SaveAsync();

                var url = $"{baseUrlResult.Data}/OrdenTrabajo/Ver/{Uri.EscapeDataString(token)}";
                return OperationResult<CrearEnlaceOrdenTrabajoDto>.SuccessResult(new CrearEnlaceOrdenTrabajoDto
                {
                    Id = enlace.Id,
                    IdOrdenTrabajo = orden.Id,
                    Url = url,
                    Token = token,
                    FechaExpiracion = enlace.FechaExpiracion,
                    DiasVigencia = dias,
                    PermiteConfirmar = permiteConfirmar
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al crear enlace público para la orden de trabajo {Id}", idOrden);
                return OperationResult<CrearEnlaceOrdenTrabajoDto>.Failure(
                    "No se pudo crear el enlace de la orden de trabajo.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<List<EnlaceOrdenTrabajoItemDto>>> ListarEnlacesAsync(int idOrden)
        {
            try
            {
                if (!await GetQuery().AnyAsync(o => o.Id == idOrden))
                    return OperationResult<List<EnlaceOrdenTrabajoItemDto>>.Failure(
                        "No se encontró la orden de trabajo.", "NOT_FOUND");

                var ahora = TimeHelper.GetArgentinaTime();
                var enlaces = await _unitOfWork.Repository<EnlaceOrdenTrabajo>().Query()
                    .AsNoTracking()
                    .Where(e => e.IdOrdenTrabajo == idOrden)
                    .OrderByDescending(e => e.Id)
                    .ToListAsync();

                var items = enlaces.Select(e => new EnlaceOrdenTrabajoItemDto
                {
                    Id = e.Id,
                    IdOrdenTrabajo = e.IdOrdenTrabajo,
                    FechaCreacion = e.RegistrationDate ?? DateTime.MinValue,
                    FechaExpiracion = e.FechaExpiracion,
                    Revocado = e.Revocado,
                    PermiteConfirmar = e.PermiteConfirmar,
                    UltimoAcceso = e.UltimoAcceso,
                    Estado = CalcularEstadoEnlace(e, ahora),
                    CreadoPor = e.RegistrationUser
                }).ToList();

                return OperationResult<List<EnlaceOrdenTrabajoItemDto>>.SuccessResult(items);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar enlaces de la orden de trabajo {Id}", idOrden);
                return OperationResult<List<EnlaceOrdenTrabajoItemDto>>.Failure(
                    "No se pudieron listar los enlaces de la orden de trabajo.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult> RevocarEnlaceAsync(int idEnlace)
        {
            try
            {
                var repo = _unitOfWork.Repository<EnlaceOrdenTrabajo>();
                var enlace = await repo.Query().FirstOrDefaultAsync(e => e.Id == idEnlace);
                if (enlace == null)
                    return OperationResult.Failure(
                        "El enlace no existe o no pertenece a su licencia.", "NOT_FOUND");

                if (!enlace.Revocado)
                {
                    enlace.Revocado = true;
                    await _unitOfWork.SaveAsync();
                }

                return OperationResult.SuccessResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al revocar enlace de orden de trabajo {Id}", idEnlace);
                return OperationResult.Failure("No se pudo revocar el enlace.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<OrdenTrabajoPublicoDto>> ObtenerPublicoAsync(string? token)
        {
            if (string.IsNullOrWhiteSpace(token))
                return OperationResult<OrdenTrabajoPublicoDto>.Failure(MensajeEnlaceNoDisponible, "NOT_FOUND");

            var tokenNormalizado = token.Trim();
            var hash = HashearToken(tokenNormalizado);

            try
            {
                EnlaceOrdenTrabajo? enlaceResuelto;
                using (var _ = _tenantAccessor.BeginSystemScope("validar enlace de orden de trabajo"))
                {
                    enlaceResuelto = await _unitOfWork.Repository<EnlaceOrdenTrabajo>().Query().AsNoTracking()
                        .FirstOrDefaultAsync(e => e.TokenHash == hash);
                }

                var ahora = TimeHelper.GetArgentinaTime();
                if (enlaceResuelto == null
                    || enlaceResuelto.Revocado
                    || enlaceResuelto.FechaExpiracion <= ahora
                    || !enlaceResuelto.IdLicencia.HasValue)
                {
                    return OperationResult<OrdenTrabajoPublicoDto>.Failure(
                        MensajeEnlaceNoDisponible, "NOT_FOUND");
                }

                var idLicencia = enlaceResuelto.IdLicencia.Value;
                using (var _ = _tenantAccessor.BeginScope(new TenantScope(
                           idLicencia,
                           null,
                           0,
                           "orden-trabajo-publico",
                           esSuperAdmin: false)))
                {
                    var enlace = await _unitOfWork.Repository<EnlaceOrdenTrabajo>().Query()
                        .FirstOrDefaultAsync(e => e.Id == enlaceResuelto.Id && e.TokenHash == hash);
                    if (enlace == null || enlace.Revocado || enlace.FechaExpiracion <= ahora)
                        return OperationResult<OrdenTrabajoPublicoDto>.Failure(
                            MensajeEnlaceNoDisponible, "NOT_FOUND");

                    enlace.UltimoAcceso = ahora;
                    await _unitOfWork.SaveAsync();

                    var orden = await CargarOrdenCompletaAsync(enlace.IdOrdenTrabajo, asNoTracking: true);
                    if (orden == null)
                        return OperationResult<OrdenTrabajoPublicoDto>.Failure(
                            MensajeEnlaceNoDisponible, "NOT_FOUND");

                    var productos = await CargarProductosDetallesAsync(new[] { orden });
                    var marca = await CargarMarcaPublicaAsync(idLicencia);
                    return OperationResult<OrdenTrabajoPublicoDto>.SuccessResult(
                        MapearPublicoDto(orden, enlace, tokenNormalizado, marca, ahora, productos));
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al validar un enlace de orden de trabajo");
                return OperationResult<OrdenTrabajoPublicoDto>.Failure(
                    MensajeEnlaceNoDisponible, "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<ConfirmarOrdenTrabajoDto>> ConfirmarAsync(
            string? token,
            ConfirmarOrdenTrabajoRequest? request)
        {
            if (string.IsNullOrWhiteSpace(token))
                return OperationResult<ConfirmarOrdenTrabajoDto>.Failure(
                    MensajeEnlaceNoDisponible, "NOT_FOUND");

            var observaciones = NormalizarTexto(request?.Observaciones);
            if (observaciones != null && observaciones.Length > MaxObservacionesConfirmacion)
                return OperationResult<ConfirmarOrdenTrabajoDto>.Failure(
                    "Las observaciones de confirmación no pueden superar los 1000 caracteres.",
                    "VALIDATION_ERROR");

            var tokenNormalizado = token.Trim();
            var hash = HashearToken(tokenNormalizado);
            var ahora = TimeHelper.GetArgentinaTime();
            var fechaReal = request?.FechaReal ?? DateOnly.FromDateTime(ahora);
            if (fechaReal == default)
                fechaReal = DateOnly.FromDateTime(ahora);

            // El contratista no tiene sesión: el contexto anónimo puede no traer
            // moneda definida y StockService usa la moneda del usuario para el
            // movimiento de consumo. Se normaliza a Peso para evitar un FK inválido.
            var usuarioContexto = _userContext.User;
            if (usuarioContexto != null && !Enum.IsDefined(typeof(Monedas), usuarioContexto.Moneda))
                usuarioContexto.Moneda = Monedas.Peso;

            var semaforo = ConfirmacionLocks.GetOrAdd(hash, _ => new SemaphoreSlim(1, 1));
            await semaforo.WaitAsync();
            try
            {
                EnlaceOrdenTrabajo? enlaceResuelto;
                int idLicencia;
                int idCampaniaInfo;
                int idUsuarioResponsable;
                string userName;

                using (var _ = _tenantAccessor.BeginSystemScope("validar enlace para confirmar orden de trabajo"))
                {
                    enlaceResuelto = await _unitOfWork.Repository<EnlaceOrdenTrabajo>().Query().AsNoTracking()
                        .FirstOrDefaultAsync(e => e.TokenHash == hash);
                    if (enlaceResuelto == null
                        || enlaceResuelto.Revocado
                        || enlaceResuelto.FechaExpiracion <= ahora
                        || !enlaceResuelto.IdLicencia.HasValue)
                    {
                        return OperationResult<ConfirmarOrdenTrabajoDto>.Failure(
                            MensajeEnlaceNoDisponible, "NOT_FOUND");
                    }

                    idLicencia = enlaceResuelto.IdLicencia.Value;
                    var info = await _unitOfWork.Repository<OrdenTrabajo>().Query().AsNoTracking()
                        .Where(o => o.Id == enlaceResuelto.IdOrdenTrabajo && o.IdLicencia == idLicencia)
                        .Select(o => new { o.IdCampania, o.IdUsuarioResponsable })
                        .FirstOrDefaultAsync();
                    if (info == null)
                        return OperationResult<ConfirmarOrdenTrabajoDto>.Failure(
                            MensajeEnlaceNoDisponible, "NOT_FOUND");

                    idCampaniaInfo = info.IdCampania;
                    idUsuarioResponsable = info.IdUsuarioResponsable;
                    userName = "Orden de trabajo";

                    if (idUsuarioResponsable > 0)
                    {
                        var usuario = await _unitOfWork.Repository<Usuario>().Query().AsNoTracking()
                            .Where(u => u.Id == idUsuarioResponsable
                                && (u.IdLicencia == null || u.IdLicencia == idLicencia))
                            .Select(u => new { u.Nombre, u.Email })
                            .FirstOrDefaultAsync();
                        if (usuario != null)
                        {
                            userName = !string.IsNullOrWhiteSpace(usuario.Nombre)
                                ? usuario.Nombre
                                : (!string.IsNullOrWhiteSpace(usuario.Email) ? usuario.Email : userName);
                        }
                    }
                }

                using var _tenant = _tenantAccessor.BeginScope(new TenantScope(
                    idLicencia,
                    idCampaniaInfo,
                    idUsuarioResponsable,
                    userName,
                    esSuperAdmin: false));

                var resultado = await EfTransactionHelper.ExecuteAsync<ConfirmarOrdenTrabajoDto>(
                    _unitOfWork.Context,
                    async () =>
                    {
                        var repoEnlace = _unitOfWork.Repository<EnlaceOrdenTrabajo>();
                        var enlace = await repoEnlace.Query()
                            .FirstOrDefaultAsync(e => e.TokenHash == hash);
                        if (enlace == null || enlace.Revocado || enlace.FechaExpiracion <= ahora)
                            return OperationResult<ConfirmarOrdenTrabajoDto>.Failure(
                                MensajeEnlaceNoDisponible, "NOT_FOUND");

                        if (_unitOfWork.Context.Database.IsRelational())
                        {
                            await _unitOfWork.Context.Database.SqlQueryRaw<int>(
                                    "SELECT Id AS Value FROM dbo.OrdenesTrabajo WITH (UPDLOCK, HOLDLOCK) WHERE Id = {0} AND IdLicencia = {1}",
                                    enlace.IdOrdenTrabajo,
                                    idLicencia)
                                .ToListAsync();
                        }

                        var orden = await CargarOrdenCompletaAsync(enlace.IdOrdenTrabajo, asNoTracking: false);
                        if (orden == null)
                            return OperationResult<ConfirmarOrdenTrabajoDto>.Failure(
                                MensajeEnlaceNoDisponible, "NOT_FOUND");

                        enlace.UltimoAcceso = ahora;

                        if (!enlace.PermiteConfirmar)
                            return OperationResult<ConfirmarOrdenTrabajoDto>.Failure(
                                "Este enlace no permite confirmar la ejecución.", "VALIDATION_ERROR");

                        if (orden.Estado == EstadoOrdenTrabajo.Confirmada)
                        {
                            await _unitOfWork.SaveAsync();
                            return OperationResult<ConfirmarOrdenTrabajoDto>.SuccessResult(new ConfirmarOrdenTrabajoDto
                            {
                                IdOrdenTrabajo = orden.Id,
                                Estado = orden.Estado,
                                EstadoNombre = orden.Estado.ToString(),
                                FechaConfirmacion = orden.FechaConfirmacion,
                                ObservacionesConfirmacion = orden.ObservacionesConfirmacion,
                                IdLaborGenerada = orden.IdLaborGenerada,
                                YaConfirmada = true,
                                Mensaje = "La orden de trabajo ya estaba confirmada."
                            });
                        }

                        if (orden.Estado == EstadoOrdenTrabajo.Cancelada)
                            return OperationResult<ConfirmarOrdenTrabajoDto>.Failure(
                                "La orden de trabajo está cancelada y no se puede confirmar.", "VALIDATION_ERROR");
                        if (orden.Estado == EstadoOrdenTrabajo.Vencida)
                            return OperationResult<ConfirmarOrdenTrabajoDto>.Failure(
                                "La orden de trabajo está vencida y no se puede confirmar.", "VALIDATION_ERROR");
                        if (orden.Estado != EstadoOrdenTrabajo.Enviada)
                            return OperationResult<ConfirmarOrdenTrabajoDto>.Failure(
                                "La orden de trabajo no está enviada para confirmar.", "VALIDATION_ERROR");

                        var campania = await _unitOfWork.Repository<Campania>().Query()
                            .FirstOrDefaultAsync(c => c.Id == orden.IdCampania);
                        if (campania == null)
                            return OperationResult<ConfirmarOrdenTrabajoDto>.Failure(
                                "La campaña de la orden no existe o no pertenece a su licencia.",
                                "VALIDATION_ERROR");
                        if (EsCampaniaCerrada(campania))
                            return OperationResult<ConfirmarOrdenTrabajoDto>.Failure(
                                "La campaña está finalizada o cancelada; no se puede generar la labor.",
                                "VALIDATION_ERROR");

                        if (!orden.IdLote.HasValue)
                            return OperationResult<ConfirmarOrdenTrabajoDto>.Failure(
                                "La orden de trabajo no tiene un lote asociado para generar la labor.",
                                "VALIDATION_ERROR");

                        var lote = await _unitOfWork.Repository<Lote>().Query()
                            .FirstOrDefaultAsync(l =>
                                l.Id == orden.IdLote.Value
                                && l.IdCampania == orden.IdCampania
                                && l.IdCampo == orden.IdCampo);
                        if (lote == null)
                            return OperationResult<ConfirmarOrdenTrabajoDto>.Failure(
                                "El lote de la orden no existe o no pertenece a la campaña.",
                                "VALIDATION_ERROR");

                        var ciclo = await _unitOfWork.Repository<CicloCultivo>().Query()
                            .Where(c => c.IdLote == lote.Id && c.IdCampania == orden.IdCampania)
                            .OrderBy(c => c.FechaFin == null ? 0 : 1)
                            .ThenByDescending(c => c.Id)
                            .FirstOrDefaultAsync();
                        if (ciclo == null)
                            return OperationResult<ConfirmarOrdenTrabajoDto>.Failure(
                                "El lote no tiene un ciclo de cultivo en la campaña para registrar la labor.",
                                "VALIDATION_ERROR");

                        var detallesStock = orden.Detalles
                            .Where(d => d.IdProducto.HasValue && d.Dosis.HasValue && d.Dosis.Value > 0m)
                            .OrderBy(d => d.Id)
                            .ToList();
                        if (detallesStock.Count > 1)
                            return OperationResult<ConfirmarOrdenTrabajoDto>.Failure(
                                "La orden de trabajo admite un solo producto consumible por labor.",
                                "VALIDATION_ERROR");
                        var detalleStock = detallesStock.FirstOrDefault();

                        Producto? productoStock = null;
                        int? idDepositoStock = null;
                        decimal? cantidadStock = null;
                        int? idUnidadDosis = null;

                        if (detalleStock != null)
                        {
                            productoStock = await _unitOfWork.Repository<Producto>().Query()
                                .FirstOrDefaultAsync(p => p.Id == detalleStock.IdProducto!.Value);
                            if (productoStock == null)
                                return OperationResult<ConfirmarOrdenTrabajoDto>.Failure(
                                    "El producto de la orden no existe o no pertenece a su licencia.",
                                    "VALIDATION_ERROR");

                            if (detalleStock.IdDeposito.HasValue)
                            {
                                var deposito = await _unitOfWork.Repository<Deposito>().Query()
                                    .FirstOrDefaultAsync(d => d.Id == detalleStock.IdDeposito.Value);
                                if (deposito == null)
                                    return OperationResult<ConfirmarOrdenTrabajoDto>.Failure(
                                        "El depósito de la orden no existe o no pertenece a su licencia.",
                                        "VALIDATION_ERROR");
                                idDepositoStock = deposito.Id;
                            }
                            else
                            {
                                var deposito = await _unitOfWork.Repository<Deposito>().Query()
                                    .Where(d => d.Activo)
                                    .OrderByDescending(d => d.EsPredeterminado)
                                    .ThenBy(d => d.Id)
                                    .FirstOrDefaultAsync();
                                if (deposito == null)
                                    return OperationResult<ConfirmarOrdenTrabajoDto>.Failure(
                                        "No hay un depósito disponible para descontar el stock del producto.",
                                        "VALIDATION_ERROR");
                                idDepositoStock = deposito.Id;
                            }

                            cantidadStock = detalleStock.Dosis;

                            if (!string.IsNullOrWhiteSpace(detalleStock.Unidad))
                            {
                                var unidadBuscada = detalleStock.Unidad.Trim();
                                var unidad = await _unitOfWork.Repository<UnidadMedida>().Query()
                                    .AsNoTracking()
                                    .Where(u => u.Activo && (u.Nombre == unidadBuscada || u.Sigla == unidadBuscada))
                                    .OrderBy(u => u.Id)
                                    .FirstOrDefaultAsync();
                                idUnidadDosis = unidad?.Id;

                                // Dosis por hectárea (l/ha, kg/ha, etc.): el consumo total
                                // se calcula sobre la superficie del lote.
                                var esPorArea = unidad != null
                                    && ((unidad.Sigla ?? string.Empty).Contains("/ha", StringComparison.OrdinalIgnoreCase)
                                        || (unidad.Nombre ?? string.Empty).Contains("hect", StringComparison.OrdinalIgnoreCase));
                                if (esPorArea)
                                {
                                    if (!lote.SuperficieHectareas.HasValue || lote.SuperficieHectareas.Value <= 0)
                                        return OperationResult<ConfirmarOrdenTrabajoDto>.Failure(
                                            "El lote no tiene superficie cargada para calcular el consumo por hectárea.",
                                            "VALIDATION_ERROR");
                                    cantidadStock = detalleStock.Dosis.Value * lote.SuperficieHectareas.Value;
                                }
                            }
                        }

                        var construccion = await ConstruirLaborAsync(
                            orden,
                            ciclo,
                            detalleStock,
                            productoStock,
                            idDepositoStock,
                            cantidadStock,
                            idUnidadDosis,
                            fechaReal,
                            observaciones,
                            ahora);
                        if (!construccion.Success)
                            return OperationResult<ConfirmarOrdenTrabajoDto>.Failure(
                                construccion.ErrorMessage, construccion.ErrorCode);

                        var labor = construccion.Data!;
                        var guardadoLabor = await _actividadService.SaveActividadAsync(new List<ILabor> { labor });
                        if (!guardadoLabor.Success)
                        {
                            return OperationResult<ConfirmarOrdenTrabajoDto>.Failure(
                                string.IsNullOrWhiteSpace(guardadoLabor.ErrorMessage)
                                    ? "No se pudo generar la labor."
                                    : guardadoLabor.ErrorMessage,
                                string.IsNullOrWhiteSpace(guardadoLabor.ErrorCode)
                                    ? "VALIDATION_ERROR"
                                    : guardadoLabor.ErrorCode);
                        }

                        if (labor.Id <= 0)
                            return OperationResult<ConfirmarOrdenTrabajoDto>.Failure(
                                "No se pudo obtener el identificador de la labor generada.", "SAVE_FAILED");

                        orden.Estado = EstadoOrdenTrabajo.Confirmada;
                        orden.FechaConfirmacion = ahora;
                        orden.ObservacionesConfirmacion = observaciones;
                        orden.IdLaborGenerada = labor.Id;
                        var guardadoOrden = await _unitOfWork.SaveAsync();
                        if (guardadoOrden <= 0)
                            return OperationResult<ConfirmarOrdenTrabajoDto>.Failure(
                                "No se pudo guardar la confirmación de la orden.", "SAVE_FAILED");

                        return OperationResult<ConfirmarOrdenTrabajoDto>.SuccessResult(new ConfirmarOrdenTrabajoDto
                        {
                            IdOrdenTrabajo = orden.Id,
                            Estado = orden.Estado,
                            EstadoNombre = orden.Estado.ToString(),
                            FechaConfirmacion = orden.FechaConfirmacion,
                            ObservacionesConfirmacion = orden.ObservacionesConfirmacion,
                            IdLaborGenerada = orden.IdLaborGenerada,
                            YaConfirmada = false,
                            Mensaje = "Orden de trabajo confirmada y labor generada correctamente."
                        });
                    });

                return resultado;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al confirmar una orden de trabajo mediante enlace público");
                return OperationResult<ConfirmarOrdenTrabajoDto>.Failure(
                    "No se pudo confirmar la orden de trabajo.", "DATABASE_ERROR");
            }
            finally
            {
                semaforo.Release();
            }
        }

        public async Task<OperationResult<string>> ExportarTrazabilidadCsvAsync()
        {
            try
            {
                var query = GetQuery()
                    .AsNoTracking()
                    .Include(o => o.Campania)
                    .Include(o => o.Campo)
                    .Include(o => o.Lote)
                    .Include(o => o.Detalles)
                    .AsQueryable();

                if (_userContext.IdCampaña.HasValue)
                    query = query.Where(o => o.IdCampania == _userContext.IdCampaña.Value);

                var ordenes = await query
                    .OrderBy(o => o.FechaPlanificada)
                    .ThenBy(o => o.Id)
                    .ToListAsync();

                var productos = await CargarProductosDetallesAsync(ordenes);

                var sb = new StringBuilder();
                sb.AppendLine("Campania;Campo;Lote;FechaPlanificada;FechaConfirmacion;Estado;TipoLabor;Producto;RegistroSENASA;PrincipioActivo;CarenciaDias;PeriodoReingresoHoras;Dosis;Unidad;Observacion;IdLaborGenerada");

                foreach (var orden in ordenes)
                {
                    var detalles = orden.Detalles.Count > 0
                        ? orden.Detalles.OrderBy(d => d.Id).ToList()
                        : new List<OrdenTrabajoDetalle> { new() };

                    foreach (var detalle in detalles)
                    {
                        var producto = detalle.IdProducto.HasValue
                            && productos.TryGetValue(detalle.IdProducto.Value, out var encontrado)
                                ? encontrado
                                : null;
                        var productoTexto = producto?.Nombre ?? detalle.ProductoTexto;
                        var columnas = new[]
                        {
                            orden.Campania?.Nombre,
                            orden.Campo?.Nombre,
                            orden.Lote?.Nombre,
                            orden.FechaPlanificada.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                            orden.FechaConfirmacion?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                            orden.Estado.ToString(),
                            orden.TipoLabor.ToString(),
                            productoTexto,
                            producto?.RegistroSENASA,
                            producto?.PrincipioActivo,
                            producto?.CarenciaDias?.ToString(CultureInfo.InvariantCulture),
                            producto?.PeriodoReingresoHoras?.ToString(CultureInfo.InvariantCulture),
                            detalle.Dosis?.ToString(CultureInfo.InvariantCulture),
                            detalle.Unidad,
                            detalle.Observacion,
                            orden.IdLaborGenerada?.ToString(CultureInfo.InvariantCulture)
                        };

                        sb.AppendLine(string.Join(';', columnas.Select(EscaparCeldaCsv)));
                    }
                }

                return OperationResult<string>.SuccessResult(sb.ToString());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al exportar trazabilidad de órdenes de trabajo");
                return OperationResult<string>.Failure(
                    "No se pudo exportar la trazabilidad de aplicaciones.", "DATABASE_ERROR");
            }
        }

        private async Task<OrdenTrabajo?> CargarOrdenCompletaAsync(int id, bool asNoTracking)
        {
            var query = GetQuery()
                .Include(o => o.Campo)
                .Include(o => o.Lote)
                .Include(o => o.Campania)
                .Include(o => o.Detalles)
                .AsQueryable();

            if (asNoTracking)
                query = query.AsNoTracking();

            return await query.FirstOrDefaultAsync(o => o.Id == id);
        }

        private async Task<OperationResult> ValidarPayloadAsync(OrdenTrabajoInputDto dto, int idCampania)
        {
            if (!Enum.IsDefined(typeof(TipoActividadEnum), dto.TipoLabor))
                return OperationResult.Failure("El tipo de labor no es válido.", "VALIDATION_ERROR");

            if (dto.FechaPlanificada == default)
                return OperationResult.Failure("La fecha planificada es obligatoria.", "VALIDATION_ERROR");

            if (dto.Observaciones != null && dto.Observaciones.Length > MaxObservaciones)
                return OperationResult.Failure(
                    $"Las observaciones no pueden superar los {MaxObservaciones} caracteres.", "VALIDATION_ERROR");

            if (dto.CondicionesTecnicas != null && dto.CondicionesTecnicas.Length > MaxCondicionesTecnicas)
                return OperationResult.Failure(
                    $"Las condiciones técnicas no pueden superar los {MaxCondicionesTecnicas} caracteres.",
                    "VALIDATION_ERROR");

            if (dto.IdCampo <= 0 || !await ExisteEnLicenciaAsync<Campo>(dto.IdCampo))
                return OperationResult.Failure("El campo no existe o no pertenece a su licencia.", "VALIDATION_ERROR");

            if (dto.IdLote.HasValue)
            {
                if (dto.IdLote.Value <= 0)
                    return OperationResult.Failure("El lote no existe o no pertenece a su licencia.", "VALIDATION_ERROR");

                var lote = await _unitOfWork.Repository<Lote>().Query().AsNoTracking()
                    .FirstOrDefaultAsync(l => l.Id == dto.IdLote.Value);
                if (lote == null
                    || lote.IdCampo != dto.IdCampo
                    || lote.IdCampania != idCampania)
                {
                    return OperationResult.Failure(
                        "El lote no existe o no pertenece al campo y la campaña de la orden.",
                        "VALIDATION_ERROR");
                }
            }

            var detalles = dto.Detalles ?? new List<OrdenTrabajoDetalleDto>();
            foreach (var detalle in detalles)
            {
                if (detalle == null)
                    return OperationResult.Failure(
                        "La orden contiene un detalle inválido.", "VALIDATION_ERROR");

                if (detalle.IdProducto.HasValue)
                {
                    if (detalle.IdProducto.Value <= 0
                        || !await _unitOfWork.Repository<Producto>().Query()
                            .AnyAsync(p => p.Id == detalle.IdProducto.Value))
                    {
                        return OperationResult.Failure(
                            "El producto no existe o no pertenece a su licencia.", "VALIDATION_ERROR");
                    }
                }

                var texto = NormalizarTexto(detalle.ProductoTexto);
                if (!detalle.IdProducto.HasValue && string.IsNullOrWhiteSpace(texto))
                    return OperationResult.Failure(
                        "Cada detalle debe indicar un producto o un texto de producto.", "VALIDATION_ERROR");

                if (texto != null && texto.Length > MaxProductoTexto)
                    return OperationResult.Failure(
                        $"El texto del producto no puede superar los {MaxProductoTexto} caracteres.",
                        "VALIDATION_ERROR");

                if (detalle.Dosis.HasValue && detalle.Dosis.Value <= 0m)
                    return OperationResult.Failure(
                        "La dosis debe ser un número mayor a cero.", "VALIDATION_ERROR");

                var unidad = NormalizarTexto(detalle.Unidad);
                if (unidad != null && unidad.Length > MaxUnidad)
                    return OperationResult.Failure(
                        $"La unidad no puede superar los {MaxUnidad} caracteres.", "VALIDATION_ERROR");

                if (detalle.IdDeposito.HasValue
                    && (detalle.IdDeposito.Value <= 0
                        || !await _unitOfWork.Repository<Deposito>().Query()
                            .AnyAsync(d => d.Id == detalle.IdDeposito.Value)))
                {
                    return OperationResult.Failure(
                        "El depósito no existe o no pertenece a su licencia.", "VALIDATION_ERROR");
                }

                var observacion = NormalizarTexto(detalle.Observacion);
                if (observacion != null && observacion.Length > MaxObservacionDetalle)
                    return OperationResult.Failure(
                        $"La observación del detalle no puede superar los {MaxObservacionDetalle} caracteres.",
                        "VALIDATION_ERROR");
            }

            return OperationResult.SuccessResult();
        }

        private async Task<OperationResult<ILabor>> ConstruirLaborAsync(
            OrdenTrabajo orden,
            CicloCultivo ciclo,
            OrdenTrabajoDetalle? detalleStock,
            Producto? productoStock,
            int? idDepositoStock,
            decimal? cantidadStock,
            int? idUnidadDosis,
            DateOnly fechaReal,
            string? observacionesConfirmacion,
            DateTime ahora)
        {
            var observacion = ConstruirObservacionLabor(orden, detalleStock, productoStock, observacionesConfirmacion);
            var idUsuario = orden.IdUsuarioResponsable > 0 ? orden.IdUsuarioResponsable : (int?)null;
            var fecha = fechaReal.ToDateTime(TimeOnly.MinValue);
            var condiciones = Truncar(orden.CondicionesTecnicas, 200);

            ILabor labor;
            switch (orden.TipoLabor)
            {
                case TipoActividadEnum.Pulverizacion:
                    labor = new Pulverizacion
                    {
                        Dosis = detalleStock?.Dosis,
                        IdUnidadDosis = idUnidadDosis,
                        CondicionesClimaticas = condiciones ?? string.Empty,
                        IdProductoAgroquimico = productoStock?.IdCatalogo,
                        IdProductoStock = productoStock?.Id,
                        CantidadProductoStock = cantidadStock,
                        IdDepositoStock = idDepositoStock,
                        IdCicloCultivo = ciclo.Id
                    };
                    break;

                case TipoActividadEnum.Fertilizado:
                    labor = new Fertilizacion
                    {
                        Dosis = detalleStock?.Dosis,
                        IdUnidadDosis = idUnidadDosis,
                        Cantidad = detalleStock?.Dosis,
                        IdNutriente = productoStock?.IdCatalogo,
                        IdProductoStock = productoStock?.Id,
                        CantidadProductoStock = cantidadStock,
                        IdDepositoStock = idDepositoStock,
                        IdCicloCultivo = ciclo.Id
                    };
                    break;

                case TipoActividadEnum.Siembra:
                    labor = new Siembra
                    {
                        IdCultivo = ciclo.IdCultivo,
                        Densidad = detalleStock?.Dosis,
                        IdUnidadDensidad = idUnidadDosis,
                        IdProductoStock = productoStock?.Id,
                        CantidadProductoStock = cantidadStock,
                        IdDepositoStock = idDepositoStock,
                        IdCicloCultivo = ciclo.Id
                    };
                    break;

                case TipoActividadEnum.Cosecha:
                    labor = new Cosecha
                    {
                        IdCultivo = ciclo.IdCultivo,
                        IdCicloCultivo = ciclo.Id
                    };
                    break;

                case TipoActividadEnum.AnalisisSuelo:
                    labor = new AnalisisSuelo
                    {
                        IdCicloCultivo = ciclo.Id
                    };
                    break;

                case TipoActividadEnum.Riego:
                    labor = new Riego
                    {
                        IdCicloCultivo = ciclo.Id
                    };
                    break;

                case TipoActividadEnum.Monitoreo:
                    var tipoMonitoreo = await _unitOfWork.Repository<Catalogo>().Query()
                        .AsNoTracking()
                        .Where(c => c.Activo)
                        .OrderBy(c => c.Id)
                        .FirstOrDefaultAsync();
                    if (tipoMonitoreo == null)
                        return OperationResult<ILabor>.Failure(
                            "No hay un catálogo disponible para registrar el monitoreo.", "VALIDATION_ERROR");
                    labor = new Monitoreo
                    {
                        IdMonitoreo = IdMonitoreoEnum.Otro,
                        IdTipoMonitoreo = tipoMonitoreo.Id,
                        IdCicloCultivo = ciclo.Id
                    };
                    break;

                case TipoActividadEnum.Acopio:
                    labor = new Acopio
                    {
                        IdCultivo = ciclo.IdCultivo,
                        Codigo = $"OT-{orden.Id}",
                        Estado = string.Empty,
                        Ubicacion = string.Empty,
                        IdCicloCultivo = ciclo.Id
                    };
                    break;

                default:
                    labor = new OtraLabor
                    {
                        IdCicloCultivo = ciclo.Id
                    };
                    break;
            }

            labor.Id = 0;
            labor.IdLicencia = orden.IdLicencia;
            labor.IdCampania = orden.IdCampania;
            labor.IdLote = orden.IdLote ?? 0;
            labor.IdTipoActividad = (int)orden.TipoLabor;
            labor.IdUsuario = idUsuario;
            labor.IdMoneda = (int)Monedas.Peso;
            labor.Fecha = fecha;
            labor.Observacion = observacion;
            labor.Costo = null;
            labor.CostoARS = null;
            labor.CostoUSD = null;
            labor.RegistrationDate = ahora;
            labor.RegistrationUser = null;
            labor.ModificationDate = null;
            labor.ModificationUser = null;

            return OperationResult<ILabor>.SuccessResult(labor);
        }

        private static string ConstruirObservacionLabor(
            OrdenTrabajo orden,
            OrdenTrabajoDetalle? detalleStock,
            Producto? productoStock,
            string? observacionesConfirmacion)
        {
            var partes = new List<string>();
            if (!string.IsNullOrWhiteSpace(orden.Observaciones))
                partes.Add(orden.Observaciones.Trim());
            if (detalleStock != null)
            {
                var nombre = productoStock?.Nombre ?? detalleStock.ProductoTexto;
                if (!string.IsNullOrWhiteSpace(nombre))
                {
                    var dosis = detalleStock.Dosis?.ToString(CultureInfo.InvariantCulture);
                    var unidad = string.IsNullOrWhiteSpace(detalleStock.Unidad) ? string.Empty : $" {detalleStock.Unidad.Trim()}";
                    partes.Add(dosis != null ? $"Producto: {nombre} - Dosis: {dosis}{unidad}" : $"Producto: {nombre}");
                }
            }
            if (!string.IsNullOrWhiteSpace(observacionesConfirmacion))
                partes.Add(observacionesConfirmacion.Trim());

            var texto = string.Join(" - ", partes);
            if (string.IsNullOrWhiteSpace(texto))
                texto = $"Orden de trabajo #{orden.Id}";
            return texto;
        }

        private async Task<MarcaAsesorPublicaDto> CargarMarcaPublicaAsync(int idLicencia)
        {
            var licencia = await _unitOfWork.Repository<Licencia>().Query().AsNoTracking()
                .FirstOrDefaultAsync(l => l.Id == idLicencia);
            if (licencia == null || !await PlanCapacidades.PermiteMarcaAsesorAsync(_unitOfWork, licencia))
                return new MarcaAsesorPublicaDto();

            var marca = await _unitOfWork.Repository<MarcaAsesor>().Query().AsNoTracking()
                .FirstOrDefaultAsync(m => m.IdLicencia == idLicencia);
            if (marca == null)
                return new MarcaAsesorPublicaDto();

            return new MarcaAsesorPublicaDto
            {
                NombreComercial = marca.NombreComercial,
                EmailContacto = marca.EmailContacto,
                TelefonoContacto = marca.TelefonoContacto,
                LogoDataUri = CrearLogoDataUri(marca)
            };
        }

        private static OrdenTrabajoDto MapearDto(OrdenTrabajo orden)
        {
            return new OrdenTrabajoDto
            {
                Id = orden.Id,
                IdCampania = orden.IdCampania,
                CampaniaNombre = orden.Campania?.Nombre,
                IdCampo = orden.IdCampo,
                CampoNombre = orden.Campo?.Nombre,
                IdLote = orden.IdLote,
                LoteNombre = orden.Lote?.Nombre,
                TipoLabor = orden.TipoLabor,
                TipoLaborNombre = orden.TipoLabor.GetDisplayName(),
                FechaPlanificada = orden.FechaPlanificada,
                Estado = orden.Estado,
                EstadoNombre = orden.Estado.ToString(),
                Observaciones = orden.Observaciones,
                IdUsuarioResponsable = orden.IdUsuarioResponsable,
                CondicionesTecnicas = orden.CondicionesTecnicas,
                FechaConfirmacion = orden.FechaConfirmacion,
                ObservacionesConfirmacion = orden.ObservacionesConfirmacion,
                IdLaborGenerada = orden.IdLaborGenerada,
                Detalles = orden.Detalles
                    .OrderBy(d => d.Id)
                    .Select(d => new OrdenTrabajoDetalleDto
                    {
                        Id = d.Id,
                        IdProducto = d.IdProducto,
                        ProductoTexto = d.ProductoTexto,
                        Dosis = d.Dosis,
                        Unidad = d.Unidad,
                        IdDeposito = d.IdDeposito,
                        Observacion = d.Observacion
                    })
                    .ToList()
            };
        }

        private async Task<Dictionary<int, Producto>> CargarProductosDetallesAsync(IEnumerable<OrdenTrabajo> ordenes)
        {
            var ids = ordenes
                .SelectMany(o => o.Detalles)
                .Where(d => d.IdProducto.HasValue)
                .Select(d => d.IdProducto!.Value)
                .Distinct()
                .ToList();

            if (ids.Count == 0)
                return new Dictionary<int, Producto>();

            return await _unitOfWork.Repository<Producto>().Query()
                .AsNoTracking()
                .Where(p => ids.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id);
        }

        private static OrdenTrabajoPublicoDto MapearPublicoDto(
            OrdenTrabajo orden,
            EnlaceOrdenTrabajo enlace,
            string token,
            MarcaAsesorPublicaDto marca,
            DateTime ahora,
            Dictionary<int, Producto> productos)
        {
            var campaniaCerrada = orden.Campania != null && EsCampaniaCerrada(orden.Campania);
            return new OrdenTrabajoPublicoDto
            {
                Token = token,
                IdOrdenTrabajo = orden.Id,
                IdCampania = orden.IdCampania,
                NombreCampania = orden.Campania?.Nombre ?? string.Empty,
                NombreCampo = orden.Campo?.Nombre ?? string.Empty,
                NombreLote = orden.Lote?.Nombre,
                TipoLabor = orden.TipoLabor,
                TipoLaborNombre = orden.TipoLabor.GetDisplayName(),
                FechaPlanificada = orden.FechaPlanificada,
                Estado = orden.Estado,
                EstadoNombre = orden.Estado.ToString(),
                Observaciones = orden.Observaciones,
                CondicionesTecnicas = orden.CondicionesTecnicas,
                FechaConfirmacion = orden.FechaConfirmacion,
                ObservacionesConfirmacion = orden.ObservacionesConfirmacion,
                PermiteConfirmar = enlace.PermiteConfirmar,
                Confirmada = orden.Estado == EstadoOrdenTrabajo.Confirmada,
                Cancelada = orden.Estado == EstadoOrdenTrabajo.Cancelada,
                PuedeConfirmar = enlace.PermiteConfirmar
                    && orden.Estado == EstadoOrdenTrabajo.Enviada
                    && !campaniaCerrada,
                FechaExpiracion = enlace.FechaExpiracion,
                FechaActual = DateOnly.FromDateTime(ahora),
                Marca = marca,
                Detalles = orden.Detalles
                    .OrderBy(d => d.Id)
                    .Select(d =>
                    {
                        Producto? producto = null;
                        if (d.IdProducto.HasValue)
                            productos.TryGetValue(d.IdProducto.Value, out producto);

                        return new OrdenTrabajoDetallePublicoDto
                        {
                            Producto = producto?.Nombre ?? d.ProductoTexto ?? string.Empty,
                            Dosis = d.Dosis,
                            Unidad = d.Unidad,
                            Observacion = d.Observacion,
                            RegistroSENASA = producto?.RegistroSENASA,
                            PrincipioActivo = producto?.PrincipioActivo,
                            CarenciaDias = producto?.CarenciaDias,
                            PeriodoReingresoHoras = producto?.PeriodoReingresoHoras
                        };
                    })
                    .ToList()
            };
        }

        private static OrdenTrabajoDetalle CrearDetalle(OrdenTrabajoDetalleDto dto)
        {
            return new OrdenTrabajoDetalle
            {
                IdProducto = dto.IdProducto,
                ProductoTexto = NormalizarTexto(dto.ProductoTexto),
                Dosis = dto.Dosis,
                Unidad = NormalizarTexto(dto.Unidad),
                IdDeposito = dto.IdDeposito,
                Observacion = NormalizarTexto(dto.Observacion)
            };
        }

        private int ObtenerDiasVigenciaConfigurados()
        {
            var configurado = _configuration["OrdenTrabajo:ExpiracionDias"];
            if (int.TryParse(configurado, out var dias)
                && dias >= DiasVigenciaMinimo
                && dias <= DiasVigenciaMaximo)
            {
                return dias;
            }

            return DiasVigenciaPorDefecto;
        }

        private OperationResult<string> ResolverBaseUrl()
        {
            var configurada = _configuration["App:PublicBaseUrl"];
            if (string.IsNullOrWhiteSpace(configurada)
                || !Uri.TryCreate(configurada.Trim(), UriKind.Absolute, out var uri)
                || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            {
                _logger.LogError("Falta configurar App:PublicBaseUrl válida para generar enlaces de órdenes de trabajo.");
                return OperationResult<string>.Failure(MensajeUrlNoConfigurada, "CONFIGURATION_ERROR");
            }

            return OperationResult<string>.SuccessResult(configurada.Trim().TrimEnd('/'));
        }

        private static bool EsCampaniaCerrada(Campania campania)
            => campania.EstadosCampania == EstadosCamapaña.Finalizada
                || campania.EstadosCampania == EstadosCamapaña.Cancelada;

        private static string CalcularEstadoEnlace(EnlaceOrdenTrabajo enlace, DateTime ahora)
        {
            if (enlace.Revocado)
                return EstadoEnlaceRevocado;
            if (enlace.FechaExpiracion <= ahora)
                return EstadoEnlaceExpirado;
            return EstadoEnlaceActivo;
        }

        private static string? CrearLogoDataUri(MarcaAsesor? marca)
        {
            if (marca?.LogoContenido is not { Length: > 0 } contenido)
                return null;

            if (!MarcaAsesorService.TryDetectarFormatoImagen(contenido, out var contentType, out _))
                return null;

            return $"data:{contentType};base64,{Convert.ToBase64String(contenido)}";
        }

        private static string GenerarToken()
        {
            var bytes = RandomNumberGenerator.GetBytes(TokenBytes);
            return Convert.ToBase64String(bytes)
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');
        }

        private static string HashearToken(string token)
            => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

        private static string? NormalizarTexto(string? texto)
            => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

        private static string? Truncar(string? texto, int max)
            => string.IsNullOrWhiteSpace(texto) ? null : (texto.Trim().Length <= max ? texto.Trim() : texto.Trim()[..max]);

        private static string EscaparCeldaCsv(string? valor)
        {
            var texto = valor ?? string.Empty;
            // Mitiga inyección de fórmulas CSV al abrir en Excel/Sheets,
            // sin alterar números negativos válidos.
            if (texto.Length > 0
                && (texto[0] == '=' || texto[0] == '+' || texto[0] == '-' || texto[0] == '@')
                && !(texto[0] != '@' && texto[0] != '='
                     && (decimal.TryParse(texto, NumberStyles.Number, CultureInfo.GetCultureInfo("es-AR"), out _)
                         || decimal.TryParse(texto, NumberStyles.Number, CultureInfo.InvariantCulture, out _))))
                texto = "'" + texto;
            if (texto.Contains(';') || texto.Contains('"') || texto.Contains('\n') || texto.Contains('\r'))
                return "\"" + texto.Replace("\"", "\"\"") + "\"";
            return texto;
        }
    }
}
