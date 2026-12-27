using System.Security.Cryptography;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Portal público de solo lectura con token opaco de 256 bits (solo hash
    /// SHA-256 en base), expiración configurable y revocación. La resolución del
    /// token usa un scope de sistema acotado y todas las consultas posteriores
    /// se filtran explícitamente por la licencia/campaña/campo del enlace.
    /// </summary>
    public class PortalPublicoService : ServiceBase<EnlacePortalPublico>, IPortalPublicoService
    {
        public const int DiasVigenciaPorDefecto = 30;
        public const int DiasVigenciaMinimo = 1;
        public const int DiasVigenciaMaximo = 365;

        private const int TokenBytes = 32;
        private const string MensajeEnlaceNoDisponible = "El enlace no existe o ya no está disponible.";
        private const string MensajeUrlNoConfigurada = "No hay una URL pública configurada para generar el enlace del portal.";
        private const string EstadoActivo = "Activo";
        private const string EstadoExpirado = "Expirado";
        private const string EstadoRevocado = "Revocado";

        private readonly ITenantScopeAccessor _tenantAccessor;
        private readonly IConfiguration _configuration;
        private readonly IPdfService _pdfService;

        public PortalPublicoService(
            IUnitOfWork unitOfWork,
            ILogger<ServiceBase<EnlacePortalPublico>> logger,
            IUserContext userContext,
            ITenantScopeAccessor tenantAccessor,
            IConfiguration configuration,
            IPdfService pdfService)
            : base(unitOfWork, logger, userContext)
        {
            _tenantAccessor = tenantAccessor;
            _configuration = configuration;
            _pdfService = pdfService;
        }

        public async Task<OperationResult<CrearEnlacePortalDto>> CrearAsync(
            int idCampania,
            int? idCampo,
            int? diasVigencia,
            string? urlBase = null)
        {
            if (AlcanceClienteAsesor.EsUsuarioAcotado(_userContext))
                return AlcanceClienteAsesor.FalloEscritura<CrearEnlacePortalDto>();

            try
            {
                if (idCampania <= 0 || !await _unitOfWork.Repository<Campania>().Query().AnyAsync(c => c.Id == idCampania))
                    return OperationResult<CrearEnlacePortalDto>.Failure(
                        "La campaña no existe o no pertenece a su licencia.", "VALIDATION_ERROR");

                if (idCampo.HasValue)
                {
                    if (idCampo.Value <= 0)
                        return OperationResult<CrearEnlacePortalDto>.Failure(
                            "El campo no existe o no pertenece a su licencia.", "VALIDATION_ERROR");

                    var campoExiste = await _unitOfWork.Repository<Campo>().Query().AnyAsync(c => c.Id == idCampo.Value);
                    if (!campoExiste)
                        return OperationResult<CrearEnlacePortalDto>.Failure(
                            "El campo no existe o no pertenece a su licencia.", "VALIDATION_ERROR");

                    var campoEnCampania = await _unitOfWork.Repository<Lote>().Query()
                        .AnyAsync(l => l.IdCampo == idCampo.Value && l.IdCampania == idCampania);
                    if (!campoEnCampania)
                        return OperationResult<CrearEnlacePortalDto>.Failure(
                            "El campo no pertenece a la campaña seleccionada.", "VALIDATION_ERROR");
                }

                int dias;
                if (diasVigencia.HasValue)
                {
                    if (diasVigencia.Value < DiasVigenciaMinimo || diasVigencia.Value > DiasVigenciaMaximo)
                        return OperationResult<CrearEnlacePortalDto>.Failure(
                            $"La vigencia del enlace debe estar entre {DiasVigenciaMinimo} y {DiasVigenciaMaximo} días.",
                            "VALIDATION_ERROR");
                    dias = diasVigencia.Value;
                }
                else
                {
                    dias = ObtenerDiasVigenciaConfigurados();
                }

                _ = urlBase;
                var baseUrlResult = ResolverBaseUrl();
                if (!baseUrlResult.Success)
                    return OperationResult<CrearEnlacePortalDto>.Failure(
                        baseUrlResult.ErrorMessage, baseUrlResult.ErrorCode);

                var ahora = TimeHelper.GetArgentinaTime();
                var token = GenerarToken();
                var enlace = new EnlacePortalPublico
                {
                    IdCampania = idCampania,
                    IdCampo = idCampo,
                    TokenHash = HashearToken(token),
                    FechaCreacion = ahora,
                    FechaExpiracion = ahora.AddDays(dias),
                    DiasVigencia = dias,
                    Revocado = false
                };

                await _repository.AddAsync(enlace);
                await _unitOfWork.SaveAsync();

                var url = $"{baseUrlResult.Data}/Portal/Ver/{Uri.EscapeDataString(token)}";
                return OperationResult<CrearEnlacePortalDto>.SuccessResult(new CrearEnlacePortalDto
                {
                    Id = enlace.Id,
                    Url = url,
                    Token = token,
                    FechaExpiracion = enlace.FechaExpiracion,
                    DiasVigencia = dias
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al crear un enlace de portal público para la campaña {IdCampania}", idCampania);
                return OperationResult<CrearEnlacePortalDto>.Failure(
                    "No se pudo crear el enlace del portal público.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<List<EnlacePortalItemDto>>> ListarAsync(int? idCampania = null)
        {
            if (AlcanceClienteAsesor.EsUsuarioAcotado(_userContext))
                return AlcanceClienteAsesor.FalloEscritura<List<EnlacePortalItemDto>>();

            try
            {
                var ahora = TimeHelper.GetArgentinaTime();
                var query = GetQuery()
                    .AsNoTracking()
                    .Include(e => e.Campania)
                    .Include(e => e.Campo)
                    .AsQueryable();

                if (idCampania.HasValue)
                    query = query.Where(e => e.IdCampania == idCampania.Value);

                var enlaces = await query
                    .OrderByDescending(e => e.FechaCreacion)
                    .ThenByDescending(e => e.Id)
                    .ToListAsync();

                var resultado = enlaces.Select(enlace => new EnlacePortalItemDto
                {
                    Id = enlace.Id,
                    IdCampania = enlace.IdCampania,
                    NombreCampania = enlace.Campania!.Nombre,
                    IdCampo = enlace.IdCampo,
                    NombreCampo = enlace.Campo?.Nombre,
                    FechaCreacion = enlace.FechaCreacion,
                    FechaExpiracion = enlace.FechaExpiracion,
                    DiasVigencia = enlace.DiasVigencia,
                    Revocado = enlace.Revocado,
                    FechaRevocacion = enlace.FechaRevocacion,
                    UltimoAcceso = enlace.UltimoAcceso,
                    Estado = CalcularEstado(enlace, ahora),
                    CreadoPor = enlace.RegistrationUser
                }).ToList();

                return OperationResult<List<EnlacePortalItemDto>>.SuccessResult(resultado);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar los enlaces del portal público");
                return OperationResult<List<EnlacePortalItemDto>>.Failure(
                    "No se pudieron listar los enlaces del portal público.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult> RevocarAsync(int id)
        {
            if (AlcanceClienteAsesor.EsUsuarioAcotado(_userContext))
                return AlcanceClienteAsesor.FalloEscritura();

            try
            {
                var enlace = await GetQuery().FirstOrDefaultAsync(e => e.Id == id);
                if (enlace == null)
                    return OperationResult.Failure(
                        "El enlace no existe o no pertenece a su licencia.", "NOT_FOUND");

                if (!enlace.Revocado)
                {
                    enlace.Revocado = true;
                    enlace.FechaRevocacion = TimeHelper.GetArgentinaTime();
                    await _unitOfWork.SaveAsync();
                }

                return OperationResult.SuccessResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al revocar el enlace del portal público {Id}", id);
                return OperationResult.Failure("No se pudo revocar el enlace del portal público.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<PortalPublicoDto>> ObtenerPublicoAsync(string? token)
        {
            var enlaceResult = await ObtenerEnlaceVigenteAsync(token);
            if (!enlaceResult.Success)
                return OperationResult<PortalPublicoDto>.Failure(enlaceResult.ErrorMessage, enlaceResult.ErrorCode);

            var enlace = enlaceResult.Data!;
            try
            {
                using var _ = _tenantAccessor.BeginSystemScope("leer datos del portal público");
                return await ConstruirPortalAsync(
                    enlace.IdLicencia ?? 0,
                    enlace.IdCampania,
                    enlace.IdCampo,
                    null,
                    token!.Trim(),
                    enlace.FechaExpiracion,
                    esPortalAutenticado: false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al cargar el portal público");
                return OperationResult<PortalPublicoDto>.Failure(MensajeEnlaceNoDisponible, "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<List<PortalProductorCampaniaDto>>> ListarCampaniasProductorAsync()
        {
            try
            {
                if (!AlcanceClienteAsesor.EsUsuarioAcotado(_userContext) || !_userContext.IdLicencia.HasValue)
                    return OperationResult<List<PortalProductorCampaniaDto>>.SuccessResult(new List<PortalProductorCampaniaDto>());

                var idCliente = AlcanceClienteAsesor.ObtenerIdCliente(_userContext);
                if (!idCliente.HasValue)
                    return OperationResult<List<PortalProductorCampaniaDto>>.SuccessResult(new List<PortalProductorCampaniaDto>());

                var idLicencia = _userContext.IdLicencia.Value;
                var campanias = await _unitOfWork.Repository<Campania>().Query()
                    .AsNoTracking()
                    .Include(c => c.Lotes)
                        .ThenInclude(l => l.Campo)
                    .Where(c => c.IdLicencia == idLicencia
                        && c.Lotes.Any(l => l.Campo.IdClienteAsesor == idCliente.Value))
                    .OrderByDescending(c => c.FechaInicio)
                    .ThenByDescending(c => c.Id)
                    .ToListAsync();

                var resultado = campanias.Select(c =>
                {
                    var lotesCliente = c.Lotes
                        .Where(l => l.Campo != null && l.Campo.IdClienteAsesor == idCliente.Value)
                        .ToList();
                    return new PortalProductorCampaniaDto
                    {
                        Id = c.Id,
                        Nombre = c.Nombre,
                        Estado = c.EstadosCampania.GetDisplayName(),
                        FechaInicio = c.FechaInicio,
                        FechaFin = c.FechaFin,
                        CantidadCampos = lotesCliente.Select(l => l.IdCampo).Distinct().Count(),
                        CantidadLotes = lotesCliente.Count
                    };
                }).ToList();

                return OperationResult<List<PortalProductorCampaniaDto>>.SuccessResult(resultado);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar las campañas del portal del productor");
                return OperationResult<List<PortalProductorCampaniaDto>>.Failure(
                    "No se pudieron cargar las campañas.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<PortalPublicoDto>> ObtenerMiPortalAsync(int idCampania, int? idCampo = null)
        {
            try
            {
                if (!AlcanceClienteAsesor.EsUsuarioAcotado(_userContext) || !_userContext.IdLicencia.HasValue)
                    return OperationResult<PortalPublicoDto>.Failure(MensajeEnlaceNoDisponible, "NOT_FOUND");

                var idCliente = AlcanceClienteAsesor.ObtenerIdCliente(_userContext);
                if (!idCliente.HasValue)
                    return OperationResult<PortalPublicoDto>.Failure(MensajeEnlaceNoDisponible, "NOT_FOUND");

                var idLicencia = _userContext.IdLicencia.Value;
                var campaniaPertenece = await _unitOfWork.Repository<Campania>().Query()
                    .AnyAsync(c => c.Id == idCampania
                        && c.IdLicencia == idLicencia
                        && c.Lotes.Any(l => l.Campo.IdClienteAsesor == idCliente.Value));
                if (!campaniaPertenece)
                    return OperationResult<PortalPublicoDto>.Failure(MensajeEnlaceNoDisponible, "NOT_FOUND");

                if (idCampo.HasValue)
                {
                    var campoPertenece = await _unitOfWork.Repository<Lote>().Query()
                        .AnyAsync(l => l.IdCampania == idCampania
                            && l.IdCampo == idCampo.Value
                            && l.IdLicencia == idLicencia
                            && l.Campo.IdClienteAsesor == idCliente.Value);
                    if (!campoPertenece)
                        return OperationResult<PortalPublicoDto>.Failure(MensajeEnlaceNoDisponible, "NOT_FOUND");
                }

                return await ConstruirPortalAsync(
                    idLicencia,
                    idCampania,
                    idCampo,
                    idCliente.Value,
                    string.Empty,
                    null,
                    esPortalAutenticado: true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al cargar el portal autenticado del productor");
                return OperationResult<PortalPublicoDto>.Failure(MensajeEnlaceNoDisponible, "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<byte[]>> ObtenerPdfMiPortalAsync(int idCampania)
        {
            try
            {
                if (!AlcanceClienteAsesor.EsUsuarioAcotado(_userContext) || !_userContext.IdLicencia.HasValue)
                    return OperationResult<byte[]>.Failure(MensajeEnlaceNoDisponible, "NOT_FOUND");

                var idCliente = AlcanceClienteAsesor.ObtenerIdCliente(_userContext);
                if (!idCliente.HasValue)
                    return OperationResult<byte[]>.Failure(MensajeEnlaceNoDisponible, "NOT_FOUND");

                var idLicencia = _userContext.IdLicencia.Value;
                var campania = await _unitOfWork.Repository<Campania>().Query()
                    .AsNoTracking()
                    .Include(c => c.Lotes)
                        .ThenInclude(l => l.Campo)
                    .FirstOrDefaultAsync(c => c.Id == idCampania && c.IdLicencia == idLicencia);

                if (campania == null || campania.Lotes == null || campania.Lotes.Count == 0)
                    return OperationResult<byte[]>.Failure(MensajeEnlaceNoDisponible, "NOT_FOUND");

                // El reporte de cierre es de toda la campaña: solo se expone si la
                // campaña no tiene lotes de otros clientes.
                var exclusivaCliente = campania.Lotes.All(
                    l => l.Campo != null && l.Campo.IdClienteAsesor == idCliente.Value);
                if (!exclusivaCliente)
                    return OperationResult<byte[]>.Failure(MensajeEnlaceNoDisponible, "NOT_FOUND");

                var reporte = await _unitOfWork.Repository<ReporteCierreCampania>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(r => r.IdLicencia == idLicencia && r.IdCampania == idCampania);
                if (reporte == null)
                    return OperationResult<byte[]>.Failure(MensajeEnlaceNoDisponible, "NOT_FOUND");

                var licencia = await _unitOfWork.Repository<Licencia>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(l => l.Id == idLicencia);
                var marca = await CargarMarcaAsync(licencia);
                return await _pdfService.GenerarPdfCierreCampaniaAsync(reporte, marca);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al generar el PDF del portal del productor");
                return OperationResult<byte[]>.Failure(MensajeEnlaceNoDisponible, "DATABASE_ERROR");
            }
        }

        private async Task<OperationResult<PortalPublicoDto>> ConstruirPortalAsync(
            int idLicencia,
            int idCampania,
            int? idCampo,
            int? idClienteAsesor,
            string token,
            DateTime? fechaExpiracion,
            bool esPortalAutenticado)
        {
            var campania = await _unitOfWork.Repository<Campania>().Query().AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == idCampania && c.IdLicencia == idLicencia);
            if (campania == null)
                return OperationResult<PortalPublicoDto>.Failure(MensajeEnlaceNoDisponible, "NOT_FOUND");

            var licencia = await _unitOfWork.Repository<Licencia>().Query().AsNoTracking()
                .FirstOrDefaultAsync(l => l.Id == idLicencia);
            var marca = await CargarMarcaAsync(licencia);

            var campaniaExclusivaCliente = false;
            if (idClienteAsesor.HasValue)
            {
                var lotesCampania = await _unitOfWork.Repository<Lote>().Query().AsNoTracking()
                    .Include(l => l.Campo)
                    .Where(l => l.IdLicencia == idLicencia && l.IdCampania == idCampania)
                    .ToListAsync();
                campaniaExclusivaCliente = lotesCampania.Count > 0
                    && lotesCampania.All(l => l.Campo != null && l.Campo.IdClienteAsesor == idClienteAsesor.Value);
            }

            var sinDatosDeCampaniaCompartida = idCampo.HasValue
                || (idClienteAsesor.HasValue && !campaniaExclusivaCliente);

            var lotesQuery = _unitOfWork.Repository<Lote>().Query()
                .AsNoTracking()
                .Include(l => l.Campo)
                .Include(l => l.CicloCultivos).ThenInclude(c => c.Cultivo)
                .Include(l => l.Siembras).ThenInclude(s => s.Cultivo)
                .Where(l => l.IdLicencia == idLicencia && l.IdCampania == idCampania);
            if (idCampo.HasValue)
                lotesQuery = lotesQuery.Where(l => l.IdCampo == idCampo.Value);
            if (idClienteAsesor.HasValue)
                lotesQuery = lotesQuery.Where(l => l.Campo.IdClienteAsesor == idClienteAsesor.Value);
            var lotes = await lotesQuery.ToListAsync();
            var idsLotes = lotes.Select(l => l.Id).ToList();
            var nombresLotes = lotes.ToDictionary(l => l.Id, l => l.Nombre);

            var dto = new PortalPublicoDto
            {
                Token = token,
                NombreCampania = campania.Nombre,
                NombreCampo = idCampo.HasValue ? lotes.FirstOrDefault()?.Campo?.Nombre : null,
                FechaInicio = campania.FechaInicio,
                FechaFin = campania.FechaFin,
                EstadoCampania = campania.EstadosCampania.GetDisplayName(),
                FechaExpiracion = fechaExpiracion ?? DateTime.MaxValue,
                EsPortalAutenticado = esPortalAutenticado,
                Marca = new MarcaAsesorPublicaDto
                {
                    NombreComercial = marca?.NombreComercial,
                    EmailContacto = marca?.EmailContacto,
                    TelefonoContacto = marca?.TelefonoContacto,
                    LogoDataUri = CrearLogoDataUri(marca),
                    ColorPrimario = MarcaAsesorBranding.NormalizarColorHexVisual(marca?.ColorPrimario),
                    ColorSecundario = MarcaAsesorBranding.NormalizarColorHexVisual(marca?.ColorSecundario),
                    TextoPie = MarcaAsesorBranding.NormalizarTextoPie(marca?.TextoPie)
                },
                SuperficieTotalHa = lotes.Sum(l => l.SuperficieHectareas ?? 0m),
                CantidadLotes = lotes.Count,
                CantidadCampos = lotes.Select(l => l.IdCampo).Distinct().Count(),
                GastosDisponibles = !sinDatosDeCampaniaCompartida
            };

            dto.Lotes = lotes.Select(l => new PortalLoteDto
            {
                Id = l.Id,
                Nombre = l.Nombre,
                Campo = l.Campo!.Nombre,
                SuperficieHa = l.SuperficieHectareas,
                Cultivo = l.Siembras.Select(s => s.Cultivo?.Nombre).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n))
                    ?? l.CicloCultivos.Select(c => c.Cultivo?.Nombre).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n))
            }).OrderBy(l => l.Nombre).ToList();

            HashSet<(int IdLabor, int IdTipoActividad)>? paresLabores = null;
            if (idsLotes.Count > 0)
            {
                var superficiePorLote = lotes.ToDictionary(l => l.Id, l => l.SuperficieHectareas ?? 0m);
                var cosechas = await _unitOfWork.Repository<Cosecha>().Query().AsNoTracking()
                    .Where(c => c.IdLicencia == idLicencia && c.IdCampania == idCampania && idsLotes.Contains(c.IdLote))
                    .Select(c => new { c.IdLote, c.Rendimiento, c.SuperficieCosechada })
                    .ToListAsync();
                var toneladas = cosechas
                    .Where(c => c.Rendimiento.HasValue)
                    .Sum(c => c.Rendimiento!.Value * (c.SuperficieCosechada ?? superficiePorLote.GetValueOrDefault(c.IdLote)));
                dto.ToneladasProducidas = Math.Round(toneladas, 2);
                dto.RendimientoPromedioHa = dto.SuperficieTotalHa > 0
                    ? Math.Round(toneladas / dto.SuperficieTotalHa, 2)
                    : 0m;

                paresLabores = sinDatosDeCampaniaCompartida
                    ? new HashSet<(int IdLabor, int IdTipoActividad)>()
                    : null;
                await CargarLaboresAsync(dto, idLicencia, idCampania, idsLotes, nombresLotes, paresLabores);

                if (sinDatosDeCampaniaCompartida)
                {
                    // Los gastos son de campaña (no tienen campo/lote): en el portal
                    // de un campo o de un cliente con campaña compartida no se incluyen
                    // para no exponer gastos de otros clientes.
                    dto.GastosTotalesARS = 0m;
                    dto.GastosTotalesUSD = 0m;
                    dto.CostoTotalARS = dto.CostoLaboresARS;
                    dto.CostoTotalUSD = dto.CostoLaboresUSD;
                }
                else
                {
                    var gastos = await _unitOfWork.Repository<Gasto>().Query().AsNoTracking()
                        .Where(g => g.IdLicencia == idLicencia && g.IdCampania == idCampania)
                        .Select(g => new { g.CostoARS, g.CostoUSD })
                        .ToListAsync();
                    dto.GastosTotalesARS = gastos.Sum(g => g.CostoARS.GetValueOrDefault());
                    dto.GastosTotalesUSD = gastos.Sum(g => g.CostoUSD.GetValueOrDefault());
                    dto.CostoTotalARS = dto.CostoLaboresARS + dto.GastosTotalesARS;
                    dto.CostoTotalUSD = dto.CostoLaboresUSD + dto.GastosTotalesUSD;
                }
            }

            var ventasQuery = _unitOfWork.Repository<VentaGrano>().Query()
                .AsNoTracking()
                .Include(v => v.Cultivo)
                .Include(v => v.Lote)
                .Where(v => v.IdLicencia == idLicencia && v.IdCampania == idCampania && !v.Anulada);
            if (sinDatosDeCampaniaCompartida)
                ventasQuery = ventasQuery.Where(v => v.IdLote.HasValue && idsLotes.Contains(v.IdLote.Value));
            var ventas = await ventasQuery.OrderByDescending(v => v.Fecha).ThenByDescending(v => v.Id).ToListAsync();
            dto.Ventas = new PortalVentasResumenDto
            {
                Cantidad = ventas.Count,
                ToneladasVendidas = Math.Round(ventas.Sum(v => v.CantidadToneladas), 2),
                TotalARS = Math.Round(ventas.Sum(v => v.TotalARS), 2),
                TotalUSD = Math.Round(ventas.Sum(v => v.TotalUSD), 2),
                Detalle = ventas.Select(v => new PortalVentaDto
                {
                    Fecha = v.Fecha,
                    Cultivo = v.Cultivo!.Nombre,
                    Lote = v.Lote?.Nombre,
                    CantidadToneladas = v.CantidadToneladas,
                    TotalARS = v.TotalARS,
                    TotalUSD = v.TotalUSD
                }).ToList()
            };

            if (!sinDatosDeCampaniaCompartida)
            {
                var compras = await _unitOfWork.Repository<CompraProducto>().Query().AsNoTracking()
                    .Where(c => c.IdLicencia == idLicencia && c.IdCampania == idCampania)
                    .Select(c => new { c.TotalARS, c.TotalUSD })
                    .ToListAsync();
                dto.Compras = new PortalComprasResumenDto
                {
                    Cantidad = compras.Count,
                    TotalARS = compras.Sum(c => c.TotalARS),
                    TotalUSD = compras.Sum(c => c.TotalUSD)
                };
            }

            var movimientosConsumoQuery = _unitOfWork.Repository<MovimientoStock>().Query()
                .AsNoTracking()
                .Include(m => m.Producto).ThenInclude(p => p!.UnidadMedida)
                .Include(m => m.Moneda)
                .Where(m => m.IdLicencia == idLicencia && m.IdCampania == idCampania
                    && m.IdCompraProducto == null
                    && m.IdLabor != null
                    && m.IdTipoActividad != null
                    && (m.Tipo == TipoMovimientoStockEnum.Consumo
                        || m.Tipo == TipoMovimientoStockEnum.Ajuste
                        || m.Tipo == TipoMovimientoStockEnum.Devolucion));

            List<MovimientoStock> movimientosConsumo;
            if (sinDatosDeCampaniaCompartida)
            {
                var pares = paresLabores;
                if (pares == null || pares.Count == 0)
                {
                    movimientosConsumo = new List<MovimientoStock>();
                }
                else
                {
                    var candidatos = await movimientosConsumoQuery
                        .Where(m => m.IdLabor != null && m.IdTipoActividad != null)
                        .ToListAsync();
                    movimientosConsumo = candidatos
                        .Where(m => pares.Contains((m.IdLabor!.Value, m.IdTipoActividad!.Value)))
                        .ToList();
                }
            }
            else
            {
                movimientosConsumo = await movimientosConsumoQuery.ToListAsync();
            }
            dto.Consumos = CalcularConsumos(movimientosConsumo);

            if (!sinDatosDeCampaniaCompartida)
            {
                var reporte = await _unitOfWork.Repository<ReporteCierreCampania>().Query().AsNoTracking()
                    .FirstOrDefaultAsync(r => r.IdLicencia == idLicencia && r.IdCampania == idCampania);
                if (reporte != null)
                {
                    dto.Cierre = new PortalCierreDto
                    {
                        TieneReporte = true,
                        FechaCierre = reporte.FechaCreacion,
                        CostoTotalARS = reporte.CostoTotalArs,
                        CostoTotalUSD = reporte.CostoTotalUsd,
                        IngresoRealARS = reporte.IngresoRealARS,
                        IngresoRealUSD = reporte.IngresoRealUSD,
                        MargenBrutoARS = reporte.MargenBrutoARS,
                        MargenBrutoUSD = reporte.MargenBrutoUSD,
                        MargenRealARS = reporte.MargenRealARS,
                        MargenRealUSD = reporte.MargenRealUSD,
                        RentabilidadReal = reporte.RentabilidadReal,
                        PdfDisponible = true
                    };
                }
            }

            return OperationResult<PortalPublicoDto>.SuccessResult(dto);
        }

        public async Task<OperationResult<byte[]>> ObtenerPdfAsync(string? token)
        {
            var enlaceResult = await ObtenerEnlaceVigenteAsync(token);
            if (!enlaceResult.Success)
                return OperationResult<byte[]>.Failure(enlaceResult.ErrorMessage, enlaceResult.ErrorCode);

            var enlace = enlaceResult.Data!;
            if (enlace.IdCampo.HasValue)
                return OperationResult<byte[]>.Failure(MensajeEnlaceNoDisponible, "NOT_FOUND");

            try
            {
                using var _ = _tenantAccessor.BeginSystemScope("descargar PDF del portal público");
                var idLicencia = enlace.IdLicencia ?? 0;
                var reporte = await _unitOfWork.Repository<ReporteCierreCampania>().Query().AsNoTracking()
                    .FirstOrDefaultAsync(r => r.IdLicencia == idLicencia && r.IdCampania == enlace.IdCampania);
                if (reporte == null)
                    return OperationResult<byte[]>.Failure(MensajeEnlaceNoDisponible, "NOT_FOUND");

                var licencia = await _unitOfWork.Repository<Licencia>().Query().AsNoTracking()
                    .FirstOrDefaultAsync(l => l.Id == idLicencia);
                var marca = await CargarMarcaAsync(licencia);
                return await _pdfService.GenerarPdfCierreCampaniaAsync(reporte, marca);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al generar el PDF del portal público");
                return OperationResult<byte[]>.Failure(MensajeEnlaceNoDisponible, "DATABASE_ERROR");
            }
        }

        private async Task CargarLaboresAsync(
            PortalPublicoDto dto,
            int idLicencia,
            int idCampania,
            List<int> idsLotes,
            Dictionary<int, string> nombresLotes,
            HashSet<(int IdLabor, int IdTipoActividad)>? paresLabores = null)
        {
            var labores = new List<PortalLaborDto>();
            await AgregarLaboresAsync(labores, _unitOfWork.Repository<Siembra>().Query()
                .Where(x => x.IdLicencia == idLicencia && x.IdCampania == idCampania && idsLotes.Contains(x.IdLote)),
                "Siembra", nombresLotes, x => x.Fecha, x => x.IdLote, x => x.CostoARS, x => x.CostoUSD,
                x => (x.Id, x.IdTipoActividad), paresLabores);
            await AgregarLaboresAsync(labores, _unitOfWork.Repository<Fertilizacion>().Query()
                .Where(x => x.IdLicencia == idLicencia && x.IdCampania == idCampania && idsLotes.Contains(x.IdLote)),
                "Fertilización", nombresLotes, x => x.Fecha, x => x.IdLote, x => x.CostoARS, x => x.CostoUSD,
                x => (x.Id, x.IdTipoActividad), paresLabores);
            await AgregarLaboresAsync(labores, _unitOfWork.Repository<Pulverizacion>().Query()
                .Where(x => x.IdLicencia == idLicencia && x.IdCampania == idCampania && idsLotes.Contains(x.IdLote)),
                "Pulverización", nombresLotes, x => x.Fecha, x => x.IdLote, x => x.CostoARS, x => x.CostoUSD,
                x => (x.Id, x.IdTipoActividad), paresLabores);
            await AgregarLaboresAsync(labores, _unitOfWork.Repository<Riego>().Query()
                .Where(x => x.IdLicencia == idLicencia && x.IdCampania == idCampania && idsLotes.Contains(x.IdLote)),
                "Riego", nombresLotes, x => x.Fecha, x => x.IdLote, x => x.CostoARS, x => x.CostoUSD,
                x => (x.Id, x.IdTipoActividad), paresLabores);
            await AgregarLaboresAsync(labores, _unitOfWork.Repository<Monitoreo>().Query()
                .Where(x => x.IdLicencia == idLicencia && x.IdCampania == idCampania && idsLotes.Contains(x.IdLote)),
                "Monitoreo", nombresLotes, x => x.Fecha, x => x.IdLote, x => x.CostoARS, x => x.CostoUSD,
                x => (x.Id, x.IdTipoActividad), paresLabores);
            await AgregarLaboresAsync(labores, _unitOfWork.Repository<AnalisisSuelo>().Query()
                .Where(x => x.IdLicencia == idLicencia && x.IdCampania == idCampania && idsLotes.Contains(x.IdLote)),
                "Análisis de suelo", nombresLotes, x => x.Fecha, x => x.IdLote, x => x.CostoARS, x => x.CostoUSD,
                x => (x.Id, x.IdTipoActividad), paresLabores);
            await AgregarLaboresAsync(labores, _unitOfWork.Repository<Cosecha>().Query()
                .Where(x => x.IdLicencia == idLicencia && x.IdCampania == idCampania && idsLotes.Contains(x.IdLote)),
                "Cosecha", nombresLotes, x => x.Fecha, x => x.IdLote, x => x.CostoARS, x => x.CostoUSD,
                x => (x.Id, x.IdTipoActividad), paresLabores);
            await AgregarLaboresAsync(labores, _unitOfWork.Repository<OtraLabor>().Query()
                .Where(x => x.IdLicencia == idLicencia && x.IdCampania == idCampania && idsLotes.Contains(x.IdLote)),
                "Otra labor", nombresLotes, x => x.Fecha, x => x.IdLote, x => x.CostoARS, x => x.CostoUSD,
                x => (x.Id, x.IdTipoActividad), paresLabores);
            await AgregarLaboresAsync(labores, _unitOfWork.Repository<Acopio>().Query()
                .Where(x => x.IdLicencia == idLicencia && x.IdCampania == idCampania && idsLotes.Contains(x.IdLote)),
                "Acopio", nombresLotes, x => x.Fecha, x => x.IdLote, x => x.CostoARS, x => x.CostoUSD,
                x => (x.Id, x.IdTipoActividad), paresLabores);

            dto.Labores = labores
                .OrderByDescending(l => l.Fecha)
                .ThenBy(l => l.Tipo)
                .ToList();
            dto.CostoLaboresARS = labores.Sum(l => l.CostoARS.GetValueOrDefault());
            dto.CostoLaboresUSD = labores.Sum(l => l.CostoUSD.GetValueOrDefault());
        }

        private static async Task AgregarLaboresAsync<T>(
            List<PortalLaborDto> destino,
            IQueryable<T> query,
            string tipo,
            Dictionary<int, string> nombresLotes,
            Func<T, DateTime> fecha,
            Func<T, int> idLote,
            Func<T, decimal?> costoArs,
            Func<T, decimal?> costoUsd,
            Func<T, (int IdLabor, int IdTipoActividad)> parLabor,
            HashSet<(int IdLabor, int IdTipoActividad)>? paresLabores = null) where T : class
        {
            var items = await query.AsNoTracking().ToListAsync();
            foreach (var item in items)
            {
                paresLabores?.Add(parLabor(item));
                destino.Add(new PortalLaborDto
                {
                    Fecha = fecha(item),
                    Tipo = tipo,
                    Lote = nombresLotes.GetValueOrDefault(idLote(item), "Sin lote"),
                    CostoARS = costoArs(item),
                    CostoUSD = costoUsd(item)
                });
            }
        }

        private static List<PortalConsumoDto> CalcularConsumos(List<MovimientoStock> movimientos)
        {
            return movimientos
                .GroupBy(m => new
                {
                    m.IdProducto,
                    Producto = m.Producto!.Nombre,
                    Unidad = m.Producto.UnidadMedida != null ? m.Producto.UnidadMedida.Nombre : string.Empty,
                    Moneda = m.Moneda!.Codigo
                })
                .Select(g => new PortalConsumoDto
                {
                    Producto = g.Key.Producto,
                    Cantidad = Math.Round(-g.Sum(m => m.Cantidad), 4),
                    Unidad = g.Key.Unidad,
                    CostoTotal = Math.Round(-g.Sum(m => (m.CostoTotal ?? 0m) * Math.Sign(m.Cantidad)), 2),
                    Moneda = g.Key.Moneda
                })
                .Where(c => c.Cantidad > 0)
                .OrderBy(c => c.Producto)
                .ToList();
        }

        private async Task<OperationResult<EnlacePortalPublico>> ObtenerEnlaceVigenteAsync(string? token)
        {
            if (string.IsNullOrWhiteSpace(token))
                return OperationResult<EnlacePortalPublico>.Failure(MensajeEnlaceNoDisponible, "NOT_FOUND");

            var hash = HashearToken(token.Trim());
            try
            {
                using var _ = _tenantAccessor.BeginSystemScope("validar enlace del portal público");
                var enlace = await _repository.Query().FirstOrDefaultAsync(e => e.TokenHash == hash);
                if (enlace == null || enlace.Revocado || enlace.FechaExpiracion <= TimeHelper.GetArgentinaTime())
                    return OperationResult<EnlacePortalPublico>.Failure(MensajeEnlaceNoDisponible, "NOT_FOUND");

                enlace.UltimoAcceso = TimeHelper.GetArgentinaTime();
                await _unitOfWork.SaveAsync();
                return OperationResult<EnlacePortalPublico>.SuccessResult(enlace);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al validar un enlace del portal público");
                return OperationResult<EnlacePortalPublico>.Failure(MensajeEnlaceNoDisponible, "DATABASE_ERROR");
            }
        }

        private async Task<MarcaAsesor?> CargarMarcaAsync(Licencia? licencia)
        {
            if (licencia == null || !await PlanCapacidades.PermiteMarcaAsesorAsync(_unitOfWork, licencia))
                return null;

            return await _unitOfWork.Repository<MarcaAsesor>().Query().AsNoTracking()
                .FirstOrDefaultAsync(m => m.IdLicencia == licencia.Id);
        }

        private int ObtenerDiasVigenciaConfigurados()
        {
            var configurado = _configuration["PortalPublico:ExpiracionDias"];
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
                _logger.LogError("Falta configurar App:PublicBaseUrl válida para generar enlaces del portal.");
                return OperationResult<string>.Failure(MensajeUrlNoConfigurada, "CONFIGURATION_ERROR");
            }

            return OperationResult<string>.SuccessResult(configurada.Trim().TrimEnd('/'));
        }

        private static string CalcularEstado(EnlacePortalPublico enlace, DateTime ahora)
        {
            if (enlace.Revocado)
                return EstadoRevocado;
            if (enlace.FechaExpiracion <= ahora)
                return EstadoExpirado;
            return EstadoActivo;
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
    }
}
