using System.Globalization;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Precios de referencia de granos.ar con caché en SQL para la pizarra y en
    /// memoria para histórico/dólar/FAS. Respeta el rate limit (120 rpm/IP)
    /// cacheando las respuestas, y ante errores devuelve el último dato cacheado
    /// marcado como desactualizado. La atribución a granos.ar y la fecha del dato
    /// viajan siempre en la respuesta.
    /// </summary>
    public class PrecioMercadoService : IPrecioMercadoService
    {
        public const string PlazaPorDefecto = "Rosario";
        public const string FuenteGranosAr = "granos.ar";
        public const string CodigoError = "GRANOS_AR_ERROR";
        public const string CodigoDeshabilitado = "GRANOS_AR_DESHABILITADO";
        public const int CacheMinutosPorDefecto = 30;
        public const int CacheHistoricoMinutosPorDefecto = 360;
        public const int DiasMinimos = 1;
        public const int DiasMaximos = 365;

        private const string MensajeDeshabilitado = "La integración con granos.ar está deshabilitada.";
        private const string MensajeErrorGeneral = "No se pudieron obtener los precios de mercado.";
        private const string CacheKeyDolar = "granosar:dolar";
        private const string CacheKeyFas = "granosar:fas";
        private const string CacheKeyHistoricoPrefijo = "granosar:historico:";

        private readonly IUnitOfWork _unitOfWork;
        private readonly ILogger<PrecioMercadoService> _logger;
        private readonly IGranosArClient _client;
        private readonly IMemoryCache _cache;
        private readonly IConfiguration _configuration;
        private readonly ITenantScopeAccessor _tenantAccessor;

        public PrecioMercadoService(
            IUnitOfWork unitOfWork,
            ILogger<PrecioMercadoService> logger,
            IGranosArClient client,
            IMemoryCache cache,
            IConfiguration configuration,
            ITenantScopeAccessor tenantAccessor)
        {
            _unitOfWork = unitOfWork;
            _logger = logger;
            _client = client;
            _cache = cache;
            _configuration = configuration;
            _tenantAccessor = tenantAccessor;
        }

        public async Task<OperationResult<GranosArPizarraDto>> ObtenerPizarraAsync(
            bool forzarActualizacion = false,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var habilitado = EstaHabilitado();
                if (habilitado && !forzarActualizacion)
                {
                    var cacheVigente = await LeerCachePizarraAsync();
                    if (cacheVigente != null
                        && (Ahora() - cacheVigente.FetchedAt).TotalMinutes < ObtenerCacheMinutos())
                    {
                        return OperationResult<GranosArPizarraDto>.SuccessResult(
                            ConstruirPizarraDesdeCache(cacheVigente, desactualizado: false, mensajeError: null));
                    }
                }

                if (habilitado)
                {
                    var api = await _client.ObtenerPizarraAsync(cancellationToken);
                    if (api.Success && api.Data != null)
                    {
                        var ahora = Ahora();
                        await GuardarCachePizarraAsync(api.Data, ahora);
                        return OperationResult<GranosArPizarraDto>.SuccessResult(
                            ConstruirPizarraDesdeApi(api.Data, ahora));
                    }

                    var fallback = await LeerCachePizarraAsync();
                    if (fallback != null)
                    {
                        return OperationResult<GranosArPizarraDto>.SuccessResult(
                            ConstruirPizarraDesdeCache(fallback, desactualizado: true, api.ErrorMessage));
                    }

                    return OperationResult<GranosArPizarraDto>.Failure(
                        api.ErrorMessage,
                        string.IsNullOrWhiteSpace(api.ErrorCode) ? CodigoError : api.ErrorCode);
                }

                var cacheDeshabilitado = await LeerCachePizarraAsync();
                if (cacheDeshabilitado != null)
                {
                    return OperationResult<GranosArPizarraDto>.SuccessResult(
                        ConstruirPizarraDesdeCache(cacheDeshabilitado, desactualizado: true, MensajeDeshabilitado));
                }

                return OperationResult<GranosArPizarraDto>.Failure(MensajeDeshabilitado, CodigoDeshabilitado);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener la pizarra de granos.ar");
                return OperationResult<GranosArPizarraDto>.Failure(MensajeErrorGeneral, "DATABASE_ERROR");
            }
        }

        public Task<OperationResult<GranosArPizarraDto>> ActualizarAsync(CancellationToken cancellationToken = default)
            => ObtenerPizarraAsync(forzarActualizacion: true, cancellationToken);

        public async Task<OperationResult<PrecioMercadoHistoricoDto>> ObtenerHistoricoAsync(
            int dias = 30,
            string? cultivo = null,
            bool forzarActualizacion = false,
            CancellationToken cancellationToken = default)
        {
            if (dias < DiasMinimos || dias > DiasMaximos)
            {
                return OperationResult<PrecioMercadoHistoricoDto>.Failure(
                    $"La cantidad de días debe estar entre {DiasMinimos} y {DiasMaximos}.", "VALIDATION_ERROR");
            }

            var cultivoNormalizado = string.IsNullOrWhiteSpace(cultivo) ? null : NormalizarCultivo(cultivo);
            try
            {
                var result = await ObtenerConCacheMemoriaAsync(
                    CacheKeyHistoricoPrefijo + dias,
                    ObtenerCacheHistoricoMinutos(),
                    ct => _client.ObtenerHistoricoAsync(dias, ct),
                    ClonarHistorico,
                    forzarActualizacion,
                    cancellationToken);

                if (result.Data is null)
                {
                    return OperationResult<PrecioMercadoHistoricoDto>.Failure(result.ErrorMessage, result.ErrorCode);
                }

                var respuesta = result.Data;
                var serie = respuesta.Valor
                    .Where(item => cultivoNormalizado == null || item.PreciosArsTn.ContainsKey(cultivoNormalizado))
                    .Select(item => new GranosArHistoricoDto
                    {
                        Fecha = item.Fecha,
                        PreciosArsTn = cultivoNormalizado == null
                            ? new Dictionary<string, decimal?>(item.PreciosArsTn)
                            : new Dictionary<string, decimal?>(item.PreciosArsTn
                                .Where(kv => kv.Key == cultivoNormalizado)
                                .ToDictionary(kv => kv.Key, kv => kv.Value))
                    })
                    .ToList();

                return OperationResult<PrecioMercadoHistoricoDto>.SuccessResult(new PrecioMercadoHistoricoDto
                {
                    Cultivo = cultivoNormalizado,
                    Dias = dias,
                    Fuente = FuenteGranosAr,
                    Atribucion = CrearAtribucion(DateOnly.FromDateTime(respuesta.FetchedAt)),
                    FetchedAt = respuesta.FetchedAt,
                    Desactualizado = respuesta.Desactualizado,
                    MensajeError = respuesta.MensajeError,
                    Serie = serie
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener el histórico de granos.ar");
                return OperationResult<PrecioMercadoHistoricoDto>.Failure(MensajeErrorGeneral, "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<GranosArDolarDto>> ObtenerDolarAsync(
            bool forzarActualizacion = false,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var result = await ObtenerConCacheMemoriaAsync(
                    CacheKeyDolar,
                    ObtenerCacheHistoricoMinutos(),
                    ct => _client.ObtenerDolarAsync(ct),
                    ClonarDolar,
                    forzarActualizacion,
                    cancellationToken);

                if (result.Data is null)
                {
                    return OperationResult<GranosArDolarDto>.Failure(result.ErrorMessage, result.ErrorCode);
                }

                var respuesta = result.Data;
                return OperationResult<GranosArDolarDto>.SuccessResult(new GranosArDolarDto
                {
                    OficialVenta = respuesta.Valor.OficialVenta,
                    OficialCompra = respuesta.Valor.OficialCompra,
                    BlueVenta = respuesta.Valor.BlueVenta,
                    BnaDivisasMayorista = respuesta.Valor.BnaDivisasMayorista,
                    BrechaPct = respuesta.Valor.BrechaPct,
                    Fuente = FuenteGranosAr,
                    Atribucion = CrearAtribucion(DateOnly.FromDateTime(respuesta.FetchedAt)),
                    FetchedAt = respuesta.FetchedAt,
                    Desactualizado = respuesta.Desactualizado,
                    MensajeError = respuesta.MensajeError
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener la cotización del dólar de granos.ar");
                return OperationResult<GranosArDolarDto>.Failure(MensajeErrorGeneral, "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<GranosArFasTeoricoDto>> ObtenerFasTeoricoAsync(
            bool forzarActualizacion = false,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var result = await ObtenerConCacheMemoriaAsync(
                    CacheKeyFas,
                    ObtenerCacheHistoricoMinutos(),
                    ct => _client.ObtenerFasTeoricoAsync(ct),
                    ClonarFas,
                    forzarActualizacion,
                    cancellationToken);

                if (result.Data is null)
                {
                    return OperationResult<GranosArFasTeoricoDto>.Failure(result.ErrorMessage, result.ErrorCode);
                }

                var respuesta = result.Data;
                var fecha = respuesta.Valor.Fecha ?? DateOnly.FromDateTime(respuesta.FetchedAt);
                return OperationResult<GranosArFasTeoricoDto>.SuccessResult(new GranosArFasTeoricoDto
                {
                    Fecha = respuesta.Valor.Fecha,
                    Fuente = respuesta.Valor.Fuente,
                    Granos = respuesta.Valor.Granos.ToDictionary(
                        kv => kv.Key,
                        kv => new GranosArFasGranoDto
                        {
                            FobUsd = kv.Value.FobUsd,
                            FasArs = kv.Value.FasArs,
                            FobVar = kv.Value.FobVar,
                            FasVar = kv.Value.FasVar
                        }),
                    Atribucion = CrearAtribucion(fecha),
                    FetchedAt = respuesta.FetchedAt,
                    Desactualizado = respuesta.Desactualizado,
                    MensajeError = respuesta.MensajeError
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener el FAS teórico de granos.ar");
                return OperationResult<GranosArFasTeoricoDto>.Failure(MensajeErrorGeneral, "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<PrecioMercadoGranoItemDto>> ObtenerReferenciaAsync(
            string? cultivo,
            CancellationToken cancellationToken = default)
        {
            var normalizado = NormalizarCultivo(cultivo);
            if (string.IsNullOrWhiteSpace(normalizado))
                return OperationResult<PrecioMercadoGranoItemDto>.Failure(
                    "Debe indicar el cultivo para consultar el precio de mercado.", "VALIDATION_ERROR");

            var pizarra = await ObtenerPizarraAsync(cancellationToken: cancellationToken);
            if (!pizarra.Success || pizarra.Data == null)
                return OperationResult<PrecioMercadoGranoItemDto>.Failure(pizarra.ErrorMessage, pizarra.ErrorCode);

            if (!pizarra.Data.Granos.TryGetValue(normalizado, out var grano))
                return OperationResult<PrecioMercadoGranoItemDto>.Failure(
                    "No hay cotización de mercado para el cultivo indicado.", "NOT_FOUND");

            return OperationResult<PrecioMercadoGranoItemDto>.SuccessResult(new PrecioMercadoGranoItemDto
            {
                Cultivo = normalizado,
                Nombre = NombreCultivo(normalizado),
                PrecioArsTn = grano.ArsTn,
                PrecioUsdTn = grano.UsdTn,
                VariacionPct = grano.VariacionPct
            });
        }

        public static string NormalizarCultivo(string? cultivo)
        {
            if (string.IsNullOrWhiteSpace(cultivo))
                return string.Empty;

            return cultivo.Trim().ToLowerInvariant()
                .Replace("á", "a")
                .Replace("é", "e")
                .Replace("í", "i")
                .Replace("ó", "o")
                .Replace("ú", "u")
                .Replace("ü", "u");
        }

        public static string NombreCultivo(string? codigo)
        {
            return NormalizarCultivo(codigo) switch
            {
                "soja" => "Soja",
                "maiz" => "Maíz",
                "trigo" => "Trigo",
                "sorgo" => "Sorgo",
                "girasol" => "Girasol",
                var otro when !string.IsNullOrEmpty(otro) => char.ToUpperInvariant(otro[0]) + otro[1..],
                _ => string.Empty
            };
        }

        private async Task<OperationResult<RespuestaCache<T>>> ObtenerConCacheMemoriaAsync<T>(
            string cacheKey,
            int minutos,
            Func<CancellationToken, Task<OperationResult<T>>> obtenerApi,
            Func<T, T> clonar,
            bool forzarActualizacion,
            CancellationToken cancellationToken) where T : class
        {
            var habilitado = EstaHabilitado();
            var ahora = Ahora();

            if (habilitado
                && !forzarActualizacion
                && _cache.TryGetValue<CacheEntry<T>>(cacheKey, out var vigente)
                && vigente != null
                && (ahora - vigente.FetchedAt).TotalMinutes < minutos)
            {
                return OperationResult<RespuestaCache<T>>.SuccessResult(
                    new RespuestaCache<T>(clonar(vigente.Valor), vigente.FetchedAt, false, null));
            }

            if (habilitado)
            {
                var api = await obtenerApi(cancellationToken);
                if (api.Success && api.Data != null)
                {
                    _cache.Set(cacheKey, new CacheEntry<T>(clonar(api.Data), ahora), TimeSpan.FromMinutes(minutos));
                    return OperationResult<RespuestaCache<T>>.SuccessResult(
                        new RespuestaCache<T>(clonar(api.Data), ahora, false, null));
                }

                if (_cache.TryGetValue<CacheEntry<T>>(cacheKey, out var vencida) && vencida != null)
                {
                    return OperationResult<RespuestaCache<T>>.SuccessResult(
                        new RespuestaCache<T>(clonar(vencida.Valor), vencida.FetchedAt, true, api.ErrorMessage));
                }

                return OperationResult<RespuestaCache<T>>.Failure(
                    api.ErrorMessage,
                    string.IsNullOrWhiteSpace(api.ErrorCode) ? CodigoError : api.ErrorCode);
            }

            if (_cache.TryGetValue<CacheEntry<T>>(cacheKey, out var cacheDeshabilitado) && cacheDeshabilitado != null)
            {
                return OperationResult<RespuestaCache<T>>.SuccessResult(
                    new RespuestaCache<T>(clonar(cacheDeshabilitado.Valor), cacheDeshabilitado.FetchedAt, true, MensajeDeshabilitado));
            }

            return OperationResult<RespuestaCache<T>>.Failure(MensajeDeshabilitado, CodigoDeshabilitado);
        }

        private async Task<CachePizarraDb?> LeerCachePizarraAsync()
        {
            var filas = await _unitOfWork.Repository<PrecioMercadoGrano>().Query()
                .AsNoTracking()
                .Where(p => p.Plaza == PlazaPorDefecto && p.Fuente == FuenteGranosAr)
                .OrderByDescending(p => p.FetchedAt)
                .ThenByDescending(p => p.Id)
                .ToListAsync();

            if (filas.Count == 0)
                return null;

            var porCultivo = filas
                .GroupBy(p => p.Cultivo)
                .ToDictionary(g => g.Key, g => g.First());

            var primera = filas[0];
            return new CachePizarraDb
            {
                Fecha = filas.Max(p => p.Fecha),
                TipoCambioBnaDivisas = filas.FirstOrDefault(p => p.TipoCambio.HasValue)?.TipoCambio,
                FuentePrecios = primera.FuentePrecios,
                FetchedAt = filas.Max(p => p.FetchedAt),
                Granos = porCultivo.ToDictionary(
                    kv => kv.Key,
                    kv => new GranosArGranoDto
                    {
                        ArsTn = kv.Value.PrecioARS,
                        UsdTn = kv.Value.PrecioUSD,
                        VariacionPct = kv.Value.VariacionPct
                    })
            };
        }

        private async Task GuardarCachePizarraAsync(GranosArPizarraDto api, DateTime ahora)
        {
            try
            {
                using var scope = _tenantAccessor.BeginSystemScope("caché de precios granos.ar");
                var fecha = api.Fecha ?? DateOnly.FromDateTime(ahora);
                var repo = _unitOfWork.Repository<PrecioMercadoGrano>();
                var existentes = await repo.Query()
                    .Where(p => p.Fecha == fecha && p.Plaza == PlazaPorDefecto && p.Fuente == FuenteGranosAr)
                    .ToListAsync();

                foreach (var (cultivo, grano) in api.Granos)
                {
                    var fila = existentes.FirstOrDefault(p => p.Cultivo == cultivo);
                    if (fila == null)
                    {
                        fila = new PrecioMercadoGrano
                        {
                            Fecha = fecha,
                            Cultivo = cultivo,
                            Plaza = PlazaPorDefecto,
                            Fuente = FuenteGranosAr
                        };
                        await repo.AddAsync(fila);
                    }

                    fila.PrecioARS = grano.ArsTn;
                    fila.PrecioUSD = grano.UsdTn;
                    fila.VariacionPct = grano.VariacionPct;
                    fila.TipoCambio = api.TipoCambioBnaDivisas;
                    fila.FuentePrecios = api.FuentePrecios;
                    fila.FetchedAt = ahora;
                    fila.PayloadJson = JsonSerializer.Serialize(new
                    {
                        ars_tn = grano.ArsTn,
                        usd_tn = grano.UsdTn,
                        variacion_pct = grano.VariacionPct
                    });
                }

                await _unitOfWork.SaveAsync();
            }
            catch (Exception ex)
            {
                // La caída de la caché no debe romper la respuesta con el dato de la API.
                _logger.LogWarning(ex, "No se pudo guardar la caché de pizarra de granos.ar");
            }
        }

        private GranosArPizarraDto ConstruirPizarraDesdeApi(GranosArPizarraDto api, DateTime ahora)
        {
            var fecha = api.Fecha ?? DateOnly.FromDateTime(ahora);
            return new GranosArPizarraDto
            {
                Fecha = api.Fecha,
                TipoCambioBnaDivisas = api.TipoCambioBnaDivisas,
                FuentePrecios = api.FuentePrecios,
                Fuente = FuenteGranosAr,
                Atribucion = CrearAtribucion(fecha),
                FetchedAt = ahora,
                Desactualizado = false,
                MensajeError = null,
                Granos = api.Granos.ToDictionary(
                    kv => kv.Key,
                    kv => new GranosArGranoDto
                    {
                        ArsTn = kv.Value.ArsTn,
                        UsdTn = kv.Value.UsdTn,
                        VariacionPct = kv.Value.VariacionPct
                    })
            };
        }

        private GranosArPizarraDto ConstruirPizarraDesdeCache(
            CachePizarraDb cache,
            bool desactualizado,
            string? mensajeError)
        {
            return new GranosArPizarraDto
            {
                Fecha = cache.Fecha,
                TipoCambioBnaDivisas = cache.TipoCambioBnaDivisas,
                FuentePrecios = cache.FuentePrecios,
                Fuente = FuenteGranosAr,
                Atribucion = CrearAtribucion(cache.Fecha),
                FetchedAt = cache.FetchedAt,
                Desactualizado = desactualizado,
                MensajeError = mensajeError,
                Granos = cache.Granos.ToDictionary(
                    kv => kv.Key,
                    kv => new GranosArGranoDto
                    {
                        ArsTn = kv.Value.ArsTn,
                        UsdTn = kv.Value.UsdTn,
                        VariacionPct = kv.Value.VariacionPct
                    })
            };
        }

        private static string CrearAtribucion(DateOnly fecha)
        {
            var fechaTexto = fecha.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            return $"Datos de mercado: granos.ar (https://granos.ar) · Fecha del dato: {fechaTexto} · Verificar en fuente original. No es asesoramiento financiero.";
        }

        private bool EstaHabilitado()
        {
            var configurado = _configuration["GranosAr:Habilitado"];
            return !bool.TryParse(configurado, out var habilitado) || habilitado;
        }

        private int ObtenerCacheMinutos()
        {
            return LeerEnteroConfig("GranosAr:CacheMinutos", CacheMinutosPorDefecto, 1, 1440);
        }

        private int ObtenerCacheHistoricoMinutos()
        {
            return LeerEnteroConfig("GranosAr:CacheHistoricoMinutos", CacheHistoricoMinutosPorDefecto, 1, 10080);
        }

        private int LeerEnteroConfig(string clave, int porDefecto, int minimo, int maximo)
        {
            var configurado = _configuration[clave];
            if (int.TryParse(configurado, out var valor) && valor >= minimo && valor <= maximo)
                return valor;
            return porDefecto;
        }

        private static DateTime Ahora() => TimeHelper.GetArgentinaTime();

        private static GranosArDolarDto ClonarDolar(GranosArDolarDto origen) => new()
        {
            OficialVenta = origen.OficialVenta,
            OficialCompra = origen.OficialCompra,
            BlueVenta = origen.BlueVenta,
            BnaDivisasMayorista = origen.BnaDivisasMayorista,
            BrechaPct = origen.BrechaPct
        };

        private static GranosArFasTeoricoDto ClonarFas(GranosArFasTeoricoDto origen) => new()
        {
            Fecha = origen.Fecha,
            Fuente = origen.Fuente,
            Granos = origen.Granos.ToDictionary(
                kv => kv.Key,
                kv => new GranosArFasGranoDto
                {
                    FobUsd = kv.Value.FobUsd,
                    FasArs = kv.Value.FasArs,
                    FobVar = kv.Value.FobVar,
                    FasVar = kv.Value.FasVar
                })
        };

        private static List<GranosArHistoricoDto> ClonarHistorico(List<GranosArHistoricoDto> origen) =>
            origen.Select(item => new GranosArHistoricoDto
            {
                Fecha = item.Fecha,
                PreciosArsTn = new Dictionary<string, decimal?>(item.PreciosArsTn)
            }).ToList();

        private sealed class CacheEntry<T>
        {
            public CacheEntry(T valor, DateTime fetchedAt)
            {
                Valor = valor;
                FetchedAt = fetchedAt;
            }

            public T Valor { get; }
            public DateTime FetchedAt { get; }
        }

        private sealed class RespuestaCache<T>
        {
            public RespuestaCache(T valor, DateTime fetchedAt, bool desactualizado, string? mensajeError)
            {
                Valor = valor;
                FetchedAt = fetchedAt;
                Desactualizado = desactualizado;
                MensajeError = mensajeError;
            }

            public T Valor { get; }
            public DateTime FetchedAt { get; }
            public bool Desactualizado { get; }
            public string? MensajeError { get; }
        }

        private sealed class CachePizarraDb
        {
            public DateOnly Fecha { get; init; }
            public decimal? TipoCambioBnaDivisas { get; init; }
            public string? FuentePrecios { get; init; }
            public DateTime FetchedAt { get; init; }
            public Dictionary<string, GranosArGranoDto> Granos { get; init; } = new();
        }
    }
}


