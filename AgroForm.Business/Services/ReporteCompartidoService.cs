using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Links públicos de solo lectura al reporte de cierre de una campaña.
    /// El token se genera con CSPRNG, se guarda solo hasheado (SHA-256) y
    /// puede expirar o revocarse. El acceso público valida el token y luego
    /// lee el reporte filtrando explícitamente por licencia y campaña dentro
    /// de un scope de sistema acotado.
    /// </summary>
    public class ReporteCompartidoService : ServiceBase<ReporteCompartido>, IReporteCompartidoService
    {
        public const int DiasVigenciaPorDefecto = 30;
        public const int DiasVigenciaMinimo = 1;
        public const int DiasVigenciaMaximo = 365;

        private const int TokenBytes = 32;
        private const string MensajeEnlaceNoDisponible = "El enlace no existe o ya no está disponible.";
        private const string MensajeUrlNoConfigurada = "No hay una URL pública configurada para generar el enlace compartido.";
        private const string EstadoActivo = "Activo";
        private const string EstadoExpirado = "Expirado";
        private const string EstadoRevocado = "Revocado";

        private readonly ITenantScopeAccessor _tenantAccessor;
        private readonly IConfiguration _configuration;
        private readonly IPdfService _pdfService;

        public ReporteCompartidoService(
            IUnitOfWork unitOfWork,
            ILogger<ServiceBase<ReporteCompartido>> logger,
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

        public async Task<OperationResult<CrearReporteCompartidoDto>> CrearAsync(int idCampania, int? diasVigencia, string? urlBase)
        {
            try
            {
                // Los query filters restringen la existencia de la campaña y
                // del reporte a la licencia activa.
                if (!await _unitOfWork.Repository<Campania>().Query().AnyAsync(c => c.Id == idCampania))
                    return OperationResult<CrearReporteCompartidoDto>.Failure(
                        "La campaña no existe o no pertenece a su licencia.", "VALIDATION_ERROR");

                if (!await _unitOfWork.Repository<ReporteCierreCampania>().Query().AnyAsync(r => r.IdCampania == idCampania))
                    return OperationResult<CrearReporteCompartidoDto>.Failure(
                        "La campaña todavía no tiene un reporte de cierre generado.", "VALIDATION_ERROR");

                int dias;
                if (diasVigencia.HasValue)
                {
                    if (diasVigencia.Value < DiasVigenciaMinimo || diasVigencia.Value > DiasVigenciaMaximo)
                        return OperationResult<CrearReporteCompartidoDto>.Failure(
                            $"La vigencia del enlace debe estar entre {DiasVigenciaMinimo} y {DiasVigenciaMaximo} días.",
                            "VALIDATION_ERROR");

                    dias = diasVigencia.Value;
                }
                else
                {
                    dias = ObtenerDiasVigenciaConfigurados();
                }

                // El host público sale solo de App:PublicBaseUrl; nunca del
                // request ni de un fallback a localhost. urlBase queda en la
                // firma por compatibilidad de contrato y se ignora.
                _ = urlBase;
                var baseUrlResult = ResolverBaseUrl();
                if (!baseUrlResult.Success)
                    return OperationResult<CrearReporteCompartidoDto>.Failure(
                        baseUrlResult.ErrorMessage, baseUrlResult.ErrorCode);

                var ahora = TimeHelper.GetArgentinaTime();
                var token = GenerarToken();
                var enlace = new ReporteCompartido
                {
                    IdCampania = idCampania,
                    TokenHash = HashearToken(token),
                    FechaCreacion = ahora,
                    FechaExpiracion = ahora.AddDays(dias),
                    DiasVigencia = dias,
                    Revocado = false
                };

                await _repository.AddAsync(enlace);
                await _unitOfWork.SaveAsync();

                var url = $"{baseUrlResult.Data}/ReporteCompartido/Ver/{Uri.EscapeDataString(token)}";
                return OperationResult<CrearReporteCompartidoDto>.SuccessResult(new CrearReporteCompartidoDto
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
                _logger.LogError(ex, "Error al crear un enlace de reporte compartido para la campaña {IdCampania}", idCampania);
                return OperationResult<CrearReporteCompartidoDto>.Failure(
                    "No se pudo crear el enlace del reporte compartido.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<List<ReporteCompartidoItemDto>>> ListarAsync(int idCampania)
        {
            try
            {
                var ahora = TimeHelper.GetArgentinaTime();
                var enlaces = await GetQuery()
                    .AsNoTracking()
                    .Where(r => r.IdCampania == idCampania)
                    .OrderByDescending(r => r.FechaCreacion)
                    .ThenByDescending(r => r.Id)
                    .ToListAsync();

                var resultado = enlaces.Select(enlace => new ReporteCompartidoItemDto
                {
                    Id = enlace.Id,
                    FechaCreacion = enlace.FechaCreacion,
                    FechaExpiracion = enlace.FechaExpiracion,
                    Revocado = enlace.Revocado,
                    Estado = CalcularEstado(enlace, ahora)
                }).ToList();

                return OperationResult<List<ReporteCompartidoItemDto>>.SuccessResult(resultado);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar los enlaces del reporte compartido de la campaña {IdCampania}", idCampania);
                return OperationResult<List<ReporteCompartidoItemDto>>.Failure(
                    "No se pudieron listar los enlaces compartidos.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult> RevocarAsync(int id)
        {
            try
            {
                var enlace = await GetQuery().FirstOrDefaultAsync(r => r.Id == id);
                if (enlace == null)
                    return OperationResult.Failure("El enlace no existe o no pertenece a su licencia.", "NOT_FOUND");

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
                _logger.LogError(ex, "Error al revocar el enlace de reporte compartido {Id}", id);
                return OperationResult.Failure("No se pudo revocar el enlace compartido.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<ReporteCompartidoPublicoDto>> ObtenerParaVerAsync(string? token)
        {
            var acceso = await ObtenerAccesoAsync(token);
            if (!acceso.Success)
                return OperationResult<ReporteCompartidoPublicoDto>.Failure(acceso.ErrorMessage, acceso.ErrorCode);

            var enlace = acceso.Data!.Enlace;
            var reporte = acceso.Data.Reporte;
            var marca = acceso.Data.Marca;

            return OperationResult<ReporteCompartidoPublicoDto>.SuccessResult(new ReporteCompartidoPublicoDto
            {
                Token = acceso.Data.Token,
                NombreCampania = reporte.NombreCampania,
                FechaInicio = reporte.FechaInicio,
                FechaFin = reporte.FechaFin,
                FechaExpiracion = enlace.FechaExpiracion,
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
                SuperficieTotalHa = reporte.SuperficieTotalHa,
                ToneladasProducidas = reporte.ToneladasProducidas,
                RendimientoPromedioHa = reporte.RendimientoPromedioHa,
                CostoTotalArs = reporte.CostoTotalArs,
                CostoTotalUsd = reporte.CostoTotalUsd,
                CostoPorHaArs = reporte.CostoPorHaArs,
                CostoPorHaUsd = reporte.CostoPorHaUsd,
                CostoPorToneladaArs = reporte.CostoPorToneladaArs,
                CostoPorToneladaUsd = reporte.CostoPorToneladaUsd,
                MargenBrutoARS = reporte.MargenBrutoARS,
                MargenBrutoUSD = reporte.MargenBrutoUSD,
                RentabilidadProyectada = reporte.RentabilidadProyectada,
                VentasDisponibles = reporte.CantidadVentas > 0,
                ToneladasVendidas = reporte.ToneladasVendidas,
                CantidadVentas = reporte.CantidadVentas,
                IngresoRealARS = reporte.IngresoRealARS,
                IngresoRealUSD = reporte.IngresoRealUSD,
                MargenRealARS = reporte.MargenRealARS,
                MargenRealUSD = reporte.MargenRealUSD,
                RentabilidadReal = reporte.RentabilidadReal,
                PrecioConfigurado = reporte.PrecioConfigurado,
                MargenDisponible = reporte.MargenDisponible,
                MensajeMargen = reporte.MensajeMargen,
                Cultivos = DeserializarLista<ResumenCultivo>(reporte.ResumenPorCultivoJson),
                Campos = DeserializarLista<ResumenCampo>(reporte.ResumenPorCampoJson)
            });
        }

        public async Task<OperationResult<byte[]>> ObtenerPdfAsync(string? token)
        {
            var acceso = await ObtenerAccesoAsync(token);
            if (!acceso.Success)
                return OperationResult<byte[]>.Failure(acceso.ErrorMessage, acceso.ErrorCode);

            return await _pdfService.GenerarPdfCierreCampaniaAsync(acceso.Data!.Reporte, acceso.Data.Marca);
        }

        private async Task<MarcaAsesor?> ResolverMarcaPermitidaAsync(Licencia? licencia, MarcaAsesor? marca)
        {
            if (marca == null)
                return null;

            return await PlanCapacidades.PermiteMarcaAsesorAsync(_unitOfWork, licencia) ? marca : null;
        }

        private async Task<OperationResult<AccesoPublico>> ObtenerAccesoAsync(string? token)
        {
            if (string.IsNullOrWhiteSpace(token))
                return OperationResult<AccesoPublico>.Failure(MensajeEnlaceNoDisponible, "NOT_FOUND");

            var tokenNormalizado = token.Trim();
            var hash = HashearToken(tokenNormalizado);

            try
            {
                ReporteCompartido? enlace;
                using (var _ = _tenantAccessor.BeginSystemScope("validar enlace de reporte compartido"))
                {
                    enlace = await _repository.Query().AsNoTracking()
                        .FirstOrDefaultAsync(r => r.TokenHash == hash);
                }

                if (enlace == null || enlace.Revocado || enlace.FechaExpiracion <= TimeHelper.GetArgentinaTime())
                    return OperationResult<AccesoPublico>.Failure(MensajeEnlaceNoDisponible, "NOT_FOUND");

                ReporteCierreCampania? reporte;
                MarcaAsesor? marca;
                using (var _ = _tenantAccessor.BeginSystemScope("leer datos del reporte compartido"))
                {
                    var idLicencia = enlace.IdLicencia;
                    var idCampania = enlace.IdCampania;

                    reporte = await _unitOfWork.Repository<ReporteCierreCampania>().Query().AsNoTracking()
                        .FirstOrDefaultAsync(r => r.IdLicencia == idLicencia && r.IdCampania == idCampania);
                    if (reporte == null)
                        return OperationResult<AccesoPublico>.Failure(MensajeEnlaceNoDisponible, "NOT_FOUND");

                    var licencia = await _unitOfWork.Repository<Licencia>().Query().AsNoTracking()
                        .FirstOrDefaultAsync(l => l.Id == idLicencia);
                    var marcaEncontrada = await _unitOfWork.Repository<MarcaAsesor>().Query().AsNoTracking()
                        .FirstOrDefaultAsync(m => m.IdLicencia == idLicencia);

                    // La marca del asesor solo se aplica si el plan de la
                    // licencia la habilita. Licencias legacy sin plan usan
                    // EsPlanGratuito como fallback; licencia inexistente falla cerrado.
                    marca = await ResolverMarcaPermitidaAsync(licencia, marcaEncontrada);
                }

                return OperationResult<AccesoPublico>.SuccessResult(
                    new AccesoPublico(enlace, reporte, marca, tokenNormalizado));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al validar un enlace de reporte compartido.");
                return OperationResult<AccesoPublico>.Failure(MensajeEnlaceNoDisponible, "DATABASE_ERROR");
            }
        }

        private int ObtenerDiasVigenciaConfigurados()
        {
            var configurado = _configuration["ReporteCompartido:ExpiracionDias"];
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
                _logger.LogError("Falta configurar App:PublicBaseUrl válida para generar enlaces compartidos.");
                return OperationResult<string>.Failure(MensajeUrlNoConfigurada, "CONFIGURATION_ERROR");
            }

            return OperationResult<string>.SuccessResult(configurada.Trim().TrimEnd('/'));
        }

        private static string CalcularEstado(ReporteCompartido enlace, DateTime ahora)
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

        private static List<T> DeserializarLista<T>(string? json) where T : class
        {
            if (string.IsNullOrWhiteSpace(json))
                return new List<T>();

            try
            {
                var lista = JsonSerializer.Deserialize<List<T>>(json);
                if (lista == null)
                    return new List<T>();

                return lista.Where(item => item != null).ToList();
            }
            catch (JsonException)
            {
                return new List<T>();
            }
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

        private sealed class AccesoPublico
        {
            public AccesoPublico(
                ReporteCompartido enlace,
                ReporteCierreCampania reporte,
                MarcaAsesor? marca,
                string token)
            {
                Enlace = enlace;
                Reporte = reporte;
                Marca = marca;
                Token = token;
            }

            public ReporteCompartido Enlace { get; }
            public ReporteCierreCampania Reporte { get; }
            public MarcaAsesor? Marca { get; }
            public string Token { get; }
        }
    }
}
