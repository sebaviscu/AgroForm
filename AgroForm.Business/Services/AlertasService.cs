using System.Globalization;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Reglas, preferencias, historial y evaluación de alertas proactivas.
    /// La evaluación de una licencia abre un system scope acotado y filtra
    /// explícitamente por IdLicencia en cada consulta de entidades de tenant.
    /// </summary>
    public class AlertasService : ServiceBase<ReglaAlerta>, IAlertasService
    {
        private const int MaxDescripcion = 300;
        private const int MaxParametrosJson = 2000;
        private const int MaxCanales = 100;
        private const int MaxMensajeAlerta = 1000;
        private const int MaxErrorAlerta = 1000;

        internal static readonly string[] CanalesValidos = { "app", "email", "push", "whatsapp" };
        private static readonly CultureInfo CulturaAr = CultureInfo.GetCultureInfo("es-AR");
        private static long _secuenciaNotificacion;

        private readonly ITenantScopeAccessor _tenantAccessor;
        private readonly IOpenMeteoService? _openMeteo;
        private readonly IEmailService? _emailService;
        private readonly IWebPushSenderService? _webPushSender;
        private readonly IAlertaWhatsAppSender? _whatsAppSender;
        private readonly IConfiguration? _configuration;
        private readonly IConsumoServicioService? _consumoServicio;

        public AlertasService(
            IUnitOfWork unitOfWork,
            ILogger<ServiceBase<ReglaAlerta>> logger,
            IUserContext userContext,
            ITenantScopeAccessor tenantAccessor,
            IOpenMeteoService? openMeteo = null,
            IEmailService? emailService = null,
            IWebPushSenderService? webPushSender = null,
            IAlertaWhatsAppSender? whatsAppSender = null,
            IConfiguration? configuration = null,
            IConsumoServicioService? consumoServicio = null)
            : base(unitOfWork, logger, userContext)
        {
            _tenantAccessor = tenantAccessor;
            _openMeteo = openMeteo;
            _emailService = emailService;
            _webPushSender = webPushSender;
            _whatsAppSender = whatsAppSender;
            _configuration = configuration;
            _consumoServicio = consumoServicio;
        }

        // ============================================================
        // Reglas
        // ============================================================

        public async Task<OperationResult<List<ReglaAlertaDto>>> ListarReglasAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                var reglas = await GetQuery()
                    .AsNoTracking()
                    .OrderByDescending(r => r.Id)
                    .ToListAsync(cancellationToken);
                return OperationResult<List<ReglaAlertaDto>>.SuccessResult(reglas.Select(MapearRegla).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar reglas de alerta");
                return OperationResult<List<ReglaAlertaDto>>.Failure("No se pudieron obtener las reglas de alerta.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<ReglaAlertaDto>> ObtenerReglaAsync(int id, CancellationToken cancellationToken = default)
        {
            try
            {
                var regla = await GetQuery()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
                return regla == null
                    ? OperationResult<ReglaAlertaDto>.Failure("No se encontró la regla de alerta.", "NOT_FOUND")
                    : OperationResult<ReglaAlertaDto>.SuccessResult(MapearRegla(regla));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener la regla de alerta {Id}", id);
                return OperationResult<ReglaAlertaDto>.Failure("No se pudo obtener la regla de alerta.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<ReglaAlertaDto>> CrearReglaAsync(ReglaAlertaRequest? request, CancellationToken cancellationToken = default)
        {
            var result = await CrearReglaInternaAsync(request, cancellationToken);
            return result.Success
                ? OperationResult<ReglaAlertaDto>.SuccessResult(MapearRegla(result.Data!))
                : OperationResult<ReglaAlertaDto>.Failure(result.ErrorMessage, result.ErrorCode);
        }

        public async Task<OperationResult<ReglaAlertaDto>> ActualizarReglaAsync(int id, ReglaAlertaRequest? request, CancellationToken cancellationToken = default)
        {
            var result = await ActualizarReglaInternaAsync(id, request, cancellationToken);
            return result.Success
                ? OperationResult<ReglaAlertaDto>.SuccessResult(MapearRegla(result.Data!))
                : OperationResult<ReglaAlertaDto>.Failure(result.ErrorMessage, result.ErrorCode);
        }

        public async Task<OperationResult> EliminarReglaAsync(int id, CancellationToken cancellationToken = default)
        {
            if (id <= 0)
                return OperationResult.Failure("La regla de alerta es inválida.", "VALIDATION_ERROR");

            try
            {
                var regla = await GetQuery().FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
                if (regla == null)
                    return OperationResult.Failure("No se encontró la regla de alerta.", "NOT_FOUND");

                await _repository.DeleteAsync(regla);
                await _unitOfWork.SaveAsync();
                return OperationResult.SuccessResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al eliminar la regla de alerta {Id}", id);
                return OperationResult.Failure("No se pudo eliminar la regla de alerta.", "DATABASE_ERROR");
            }
        }

        public override async Task<OperationResult<ReglaAlerta>> CreateAsync(ReglaAlerta entity)
        {
            var result = await CrearReglaInternaAsync(RequestDesdeEntidad(entity), default);
            return result.Success
                ? OperationResult<ReglaAlerta>.SuccessResult(result.Data!)
                : OperationResult<ReglaAlerta>.Failure(result.ErrorMessage, result.ErrorCode);
        }

        public override async Task<OperationResult<ReglaAlerta>> UpdateAsync(ReglaAlerta entity)
        {
            if (entity == null)
                return OperationResult<ReglaAlerta>.Failure("Los datos de la regla son inválidos.", "VALIDATION_ERROR");

            var result = await ActualizarReglaInternaAsync(entity.Id, RequestDesdeEntidad(entity), default);
            return result.Success
                ? OperationResult<ReglaAlerta>.SuccessResult(result.Data!)
                : OperationResult<ReglaAlerta>.Failure(result.ErrorMessage, result.ErrorCode);
        }

        public override async Task<OperationResult> DeleteAsync(int id)
            => await EliminarReglaAsync(id);

        public override async Task<OperationResult> ValidateAsync(ReglaAlerta entity)
        {
            var validacion = await ValidarReglaRequestAsync(RequestDesdeEntidad(entity), entity?.Id ?? 0, default);
            return validacion.Success
                ? OperationResult.SuccessResult()
                : OperationResult.Failure(validacion.ErrorMessage, validacion.ErrorCode);
        }

        private async Task<OperationResult<ReglaAlerta>> CrearReglaInternaAsync(ReglaAlertaRequest? request, CancellationToken cancellationToken)
        {
            var validacion = await ValidarReglaRequestAsync(request, 0, cancellationToken);
            if (!validacion.Success)
                return OperationResult<ReglaAlerta>.Failure(validacion.ErrorMessage, validacion.ErrorCode);

            var v = validacion.Data!;
            var entity = new ReglaAlerta
            {
                IdCampo = v.IdCampo,
                IdLote = v.IdLote,
                Tipo = v.Tipo,
                ParametrosJson = v.ParametrosJson,
                Canales = v.Canales,
                IdUsuarioCreador = _userContext.IdUsuario,
                Activa = v.Activa,
                Descripcion = v.Descripcion
            };

            try
            {
                await _repository.AddAsync(entity);
                await _unitOfWork.SaveAsync();
                return OperationResult<ReglaAlerta>.SuccessResult(entity);
            }
            catch (TenantViolationException)
            {
                return OperationResult<ReglaAlerta>.Failure("No se pudo guardar la regla de alerta.", "VALIDATION_ERROR");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al crear regla de alerta");
                return OperationResult<ReglaAlerta>.Failure("No se pudo guardar la regla de alerta.", "DATABASE_ERROR");
            }
        }

        private async Task<OperationResult<ReglaAlerta>> ActualizarReglaInternaAsync(int id, ReglaAlertaRequest? request, CancellationToken cancellationToken)
        {
            if (id <= 0)
                return OperationResult<ReglaAlerta>.Failure("La regla de alerta es inválida.", "VALIDATION_ERROR");

            if (request != null && request.Id != 0 && request.Id != id)
                return OperationResult<ReglaAlerta>.Failure("El identificador de la regla no coincide.", "VALIDATION_ERROR");

            try
            {
                var original = await GetQuery().FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
                if (original == null)
                    return OperationResult<ReglaAlerta>.Failure("No se encontró la regla de alerta.", "NOT_FOUND");

                var validacion = await ValidarReglaRequestAsync(request, id, cancellationToken);
                if (!validacion.Success)
                    return OperationResult<ReglaAlerta>.Failure(validacion.ErrorMessage, validacion.ErrorCode);

                var v = validacion.Data!;
                // Nunca se mueve el creador ni la licencia desde el payload.
                original.IdCampo = v.IdCampo;
                original.IdLote = v.IdLote;
                original.Tipo = v.Tipo;
                original.ParametrosJson = v.ParametrosJson;
                original.Canales = v.Canales;
                original.Activa = v.Activa;
                original.Descripcion = v.Descripcion;

                await _unitOfWork.SaveAsync();
                return OperationResult<ReglaAlerta>.SuccessResult(original);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al actualizar la regla de alerta {Id}", id);
                return OperationResult<ReglaAlerta>.Failure("No se pudo guardar la regla de alerta.", "DATABASE_ERROR");
            }
        }

        private sealed class ReglaValidada
        {
            public int? IdCampo { get; init; }
            public int? IdLote { get; init; }
            public TipoAlerta Tipo { get; init; }
            public string? ParametrosJson { get; init; }
            public string Canales { get; init; } = string.Empty;
            public bool Activa { get; init; }
            public string? Descripcion { get; init; }
        }

        private async Task<OperationResult<ReglaValidada>> ValidarReglaRequestAsync(
            ReglaAlertaRequest? request,
            int idActual,
            CancellationToken cancellationToken)
        {
            if (request == null)
                return OperationResult<ReglaValidada>.Failure("Los datos de la regla son inválidos.", "VALIDATION_ERROR");

            if (!Enum.IsDefined(typeof(TipoAlerta), request.Tipo))
                return OperationResult<ReglaValidada>.Failure("El tipo de alerta no es válido.", "VALIDATION_ERROR");

            var descripcion = string.IsNullOrWhiteSpace(request.Descripcion) ? null : request.Descripcion.Trim();
            if (descripcion != null && descripcion.Length > MaxDescripcion)
                return OperationResult<ReglaValidada>.Failure($"La descripción no puede superar los {MaxDescripcion} caracteres.", "VALIDATION_ERROR");

            if (!_userContext.IdLicencia.HasValue)
                return OperationResult<ReglaValidada>.Failure("No hay una licencia activa para guardar la regla.", "VALIDATION_ERROR");

            int? idCampo = request.IdCampo is > 0 ? request.IdCampo : null;
            int? idLote = request.IdLote is > 0 ? request.IdLote : null;
            if (request.IdCampo.HasValue && request.IdCampo.Value <= 0)
                return OperationResult<ReglaValidada>.Failure("El campo seleccionado no es válido.", "VALIDATION_ERROR");
            if (request.IdLote.HasValue && request.IdLote.Value <= 0)
                return OperationResult<ReglaValidada>.Failure("El lote seleccionado no es válido.", "VALIDATION_ERROR");

            if (idCampo.HasValue)
            {
                var existeCampo = await _unitOfWork.Repository<Campo>().Query()
                    .AnyAsync(c => c.Id == idCampo.Value, cancellationToken);
                if (!existeCampo)
                    return OperationResult<ReglaValidada>.Failure("El campo no existe o no pertenece a su licencia.", "NOT_FOUND");
            }

            if (idLote.HasValue)
            {
                var lote = await _unitOfWork.Repository<Lote>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(l => l.Id == idLote.Value, cancellationToken);
                if (lote == null)
                    return OperationResult<ReglaValidada>.Failure("El lote no existe o no pertenece a su licencia.", "NOT_FOUND");

                if (idCampo.HasValue && lote.IdCampo != idCampo.Value)
                    return OperationResult<ReglaValidada>.Failure("El lote no pertenece al campo seleccionado.", "VALIDATION_ERROR");

                idCampo ??= lote.IdCampo;
            }

            var parametros = ParsearParametros(request.Tipo, request.ParametrosJson);
            if (!parametros.Success)
                return OperationResult<ReglaValidada>.Failure(parametros.ErrorMessage, parametros.ErrorCode);

            if (request.Tipo == TipoAlerta.StockMinimo)
            {
                var p = parametros.Data!;
                var idProducto = p.IdProducto!.Value;
                var existeProducto = await _unitOfWork.Repository<Producto>().Query()
                    .AnyAsync(pr => pr.Id == idProducto, cancellationToken);
                if (!existeProducto)
                    return OperationResult<ReglaValidada>.Failure("El producto no existe o no pertenece a su licencia.", "NOT_FOUND");

                if (p.IdDeposito.HasValue)
                {
                    var existeDeposito = await _unitOfWork.Repository<Deposito>().Query()
                        .AnyAsync(d => d.Id == p.IdDeposito.Value, cancellationToken);
                    if (!existeDeposito)
                        return OperationResult<ReglaValidada>.Failure("El depósito no existe o no pertenece a su licencia.", "NOT_FOUND");
                }
            }

            var canales = NormalizarCanales(request.Canales);
            if (!canales.Success)
                return OperationResult<ReglaValidada>.Failure(canales.ErrorMessage, canales.ErrorCode);

            var canalesTexto = string.Join(",", canales.Data!);
            if (canales.Data!.Contains("whatsapp"))
            {
                var licencia = await _unitOfWork.Repository<Licencia>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(l => l.Id == _userContext.IdLicencia!.Value, cancellationToken);
                if (licencia == null)
                    return OperationResult<ReglaValidada>.Failure("No se encontró la licencia activa.", "NOT_FOUND");

                if (!await PlanCapacidades.PermiteWhatsAppAsync(_unitOfWork, licencia))
                    return OperationResult<ReglaValidada>.Failure("El plan actual no permite el canal WhatsApp.", "VALIDATION_ERROR");

                var cupo = await PlanCapacidades.CupoWhatsAppMesAsync(_unitOfWork, licencia);
                if (cupo.HasValue && cupo.Value <= 0)
                    return OperationResult<ReglaValidada>.Failure("El plan actual no tiene cupo para el canal WhatsApp.", "VALIDATION_ERROR");
            }

            return OperationResult<ReglaValidada>.SuccessResult(new ReglaValidada
            {
                IdCampo = idCampo,
                IdLote = idLote,
                Tipo = request.Tipo,
                ParametrosJson = request.ParametrosJson!.Trim(),
                Canales = canalesTexto,
                Activa = request.Activa,
                Descripcion = descripcion
            });
        }

        private static ReglaAlertaRequest RequestDesdeEntidad(ReglaAlerta? entity) => new()
        {
            Id = entity?.Id ?? 0,
            IdCampo = entity?.IdCampo,
            IdLote = entity?.IdLote,
            Tipo = entity?.Tipo ?? default,
            ParametrosJson = entity?.ParametrosJson,
            Canales = entity?.Canales,
            Activa = entity?.Activa ?? true,
            Descripcion = entity?.Descripcion
        };

        private static ReglaAlertaDto MapearRegla(ReglaAlerta r) => new()
        {
            Id = r.Id,
            IdCampo = r.IdCampo,
            IdLote = r.IdLote,
            Tipo = r.Tipo,
            ParametrosJson = r.ParametrosJson,
            Canales = r.Canales,
            IdUsuarioCreador = r.IdUsuarioCreador,
            Activa = r.Activa,
            Descripcion = r.Descripcion,
            FechaAlta = r.RegistrationDate
        };

        // ============================================================
        // Parámetros JSON por tipo
        // ============================================================

        internal sealed class ParametrosAlerta
        {
            public double? TemperaturaMinimaC { get; init; }
            public double? LluviaAcumuladaMm { get; init; }
            public double? ProbabilidadMinima { get; init; }
            public double? VientoMaxKmH { get; init; }
            public double? DeltaTMin { get; init; }
            public double? DeltaTMax { get; init; }
            public double? LluviaMaxMm { get; init; }
            public DateTime? FechaHora { get; init; }
            public string? Mensaje { get; init; }
            public int? IdProducto { get; init; }
            public decimal? Umbral { get; init; }
            public int? IdDeposito { get; init; }
        }

        internal static OperationResult<ParametrosAlerta> ParsearParametros(TipoAlerta tipo, string? json)
        {
            var texto = (json ?? string.Empty).Trim();
            if (texto.Length == 0)
                return OperationResult<ParametrosAlerta>.Failure("Los parámetros de la regla son obligatorios.", "VALIDATION_ERROR");

            if (texto.Length > MaxParametrosJson)
                return OperationResult<ParametrosAlerta>.Failure($"Los parámetros no pueden superar los {MaxParametrosJson} caracteres.", "VALIDATION_ERROR");

            Dictionary<string, JsonElement> obj;
            try
            {
                using var doc = JsonDocument.Parse(texto);
                if (doc.RootElement.ValueKind != JsonValueKind.Object)
                    return OperationResult<ParametrosAlerta>.Failure("Los parámetros deben ser un objeto JSON.", "VALIDATION_ERROR");

                obj = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    var clave = prop.Name.Trim().ToLowerInvariant();
                    if (clave.Length == 0 || !obj.TryAdd(clave, prop.Value.Clone()))
                        return OperationResult<ParametrosAlerta>.Failure("Los parámetros contienen claves vacías o duplicadas.", "VALIDATION_ERROR");
                }
            }
            catch (JsonException)
            {
                return OperationResult<ParametrosAlerta>.Failure("Los parámetros no son un JSON válido.", "VALIDATION_ERROR");
            }

            return tipo switch
            {
                TipoAlerta.Helada => ParsearHelada(obj),
                TipoAlerta.Lluvia => ParsearLluvia(obj),
                TipoAlerta.VentanaAplicacion => ParsearVentana(obj),
                TipoAlerta.Recordatorio => ParsearRecordatorio(obj),
                TipoAlerta.StockMinimo => ParsearStock(obj),
                _ => OperationResult<ParametrosAlerta>.Failure("El tipo de alerta no es válido.", "VALIDATION_ERROR")
            };
        }

        private static OperationResult<ParametrosAlerta> ParsearHelada(Dictionary<string, JsonElement> obj)
        {
            if (!SoloClaves(obj, new[] { "temperaturaminimac" }))
                return OperationResult<ParametrosAlerta>.Failure("Los parámetros de helada solo admiten TemperaturaMinimaC.", "VALIDATION_ERROR");
            if (!TryNumero(obj, "temperaturaminimac", out var tmin) || tmin < -60 || tmin > 50)
                return OperationResult<ParametrosAlerta>.Failure("TemperaturaMinimaC es obligatoria y debe estar entre -60 y 50.", "VALIDATION_ERROR");
            return OperationResult<ParametrosAlerta>.SuccessResult(new ParametrosAlerta { TemperaturaMinimaC = tmin });
        }

        private static OperationResult<ParametrosAlerta> ParsearLluvia(Dictionary<string, JsonElement> obj)
        {
            if (!SoloClaves(obj, new[] { "lluviaacumuladamm", "probabilidadminima" }))
                return OperationResult<ParametrosAlerta>.Failure("Los parámetros de lluvia admiten LluviaAcumuladaMm y ProbabilidadMinima.", "VALIDATION_ERROR");

            double? mm = null;
            if (obj.ContainsKey("lluviaacumuladamm"))
            {
                if (!TryNumero(obj, "lluviaacumuladamm", out var valor) || valor < 0 || valor > 500)
                    return OperationResult<ParametrosAlerta>.Failure("LluviaAcumuladaMm debe estar entre 0 y 500.", "VALIDATION_ERROR");
                mm = valor;
            }

            double? prob = null;
            if (obj.ContainsKey("probabilidadminima"))
            {
                if (!TryNumero(obj, "probabilidadminima", out var valor) || valor < 0 || valor > 100)
                    return OperationResult<ParametrosAlerta>.Failure("ProbabilidadMinima debe estar entre 0 y 100.", "VALIDATION_ERROR");
                prob = valor;
            }

            if (!mm.HasValue && !prob.HasValue)
                return OperationResult<ParametrosAlerta>.Failure("Indicá LluviaAcumuladaMm o ProbabilidadMinima.", "VALIDATION_ERROR");

            return OperationResult<ParametrosAlerta>.SuccessResult(new ParametrosAlerta
            {
                LluviaAcumuladaMm = mm,
                ProbabilidadMinima = prob
            });
        }

        private static OperationResult<ParametrosAlerta> ParsearVentana(Dictionary<string, JsonElement> obj)
        {
            if (!SoloClaves(obj, new[] { "vientomaxkmh", "deltatmin", "deltatmax", "lluviamaxmm" }))
                return OperationResult<ParametrosAlerta>.Failure("Los parámetros de ventana de aplicación no contienen claves válidas.", "VALIDATION_ERROR");

            if (!TryNumero(obj, "vientomaxkmh", out var viento) || viento < 0 || viento > 200)
                return OperationResult<ParametrosAlerta>.Failure("VientoMaxKmH es obligatorio y debe estar entre 0 y 200.", "VALIDATION_ERROR");
            if (!TryNumero(obj, "deltatmin", out var deltaMin) || deltaMin < -10 || deltaMin > 30)
                return OperationResult<ParametrosAlerta>.Failure("DeltaTMin es obligatorio y debe estar entre -10 y 30.", "VALIDATION_ERROR");
            if (!TryNumero(obj, "deltatmax", out var deltaMax) || deltaMax < -10 || deltaMax > 30)
                return OperationResult<ParametrosAlerta>.Failure("DeltaTMax es obligatorio y debe estar entre -10 y 30.", "VALIDATION_ERROR");
            if (deltaMin > deltaMax)
                return OperationResult<ParametrosAlerta>.Failure("DeltaTMin no puede ser mayor que DeltaTMax.", "VALIDATION_ERROR");
            if (!TryNumero(obj, "lluviamaxmm", out var lluvia) || lluvia < 0 || lluvia > 200)
                return OperationResult<ParametrosAlerta>.Failure("LluviaMaxMm es obligatorio y debe estar entre 0 y 200.", "VALIDATION_ERROR");

            return OperationResult<ParametrosAlerta>.SuccessResult(new ParametrosAlerta
            {
                VientoMaxKmH = viento,
                DeltaTMin = deltaMin,
                DeltaTMax = deltaMax,
                LluviaMaxMm = lluvia
            });
        }

        private static OperationResult<ParametrosAlerta> ParsearRecordatorio(Dictionary<string, JsonElement> obj)
        {
            if (!SoloClaves(obj, new[] { "fechahora", "mensaje" }))
                return OperationResult<ParametrosAlerta>.Failure("Los parámetros de recordatorio solo admiten FechaHora y Mensaje.", "VALIDATION_ERROR");

            if (!obj.TryGetValue("fechahora", out var fechaEl) || fechaEl.ValueKind != JsonValueKind.String)
                return OperationResult<ParametrosAlerta>.Failure("FechaHora es obligatoria y debe ser texto ISO.", "VALIDATION_ERROR");

            var fecha = ParsearFechaHoraArgentina(fechaEl.GetString());
            if (!fecha.HasValue)
                return OperationResult<ParametrosAlerta>.Failure("FechaHora no tiene un formato válido.", "VALIDATION_ERROR");

            if (!obj.TryGetValue("mensaje", out var mensajeEl) || mensajeEl.ValueKind != JsonValueKind.String)
                return OperationResult<ParametrosAlerta>.Failure("El mensaje del recordatorio es obligatorio.", "VALIDATION_ERROR");

            var mensaje = (mensajeEl.GetString() ?? string.Empty).Trim();
            if (mensaje.Length == 0 || mensaje.Length > MaxDescripcion)
                return OperationResult<ParametrosAlerta>.Failure($"El mensaje del recordatorio es obligatorio (máximo {MaxDescripcion} caracteres).", "VALIDATION_ERROR");

            return OperationResult<ParametrosAlerta>.SuccessResult(new ParametrosAlerta
            {
                FechaHora = fecha,
                Mensaje = mensaje
            });
        }

        private static OperationResult<ParametrosAlerta> ParsearStock(Dictionary<string, JsonElement> obj)
        {
            if (!SoloClaves(obj, new[] { "idproducto", "umbral", "iddeposito" }))
                return OperationResult<ParametrosAlerta>.Failure("Los parámetros de stock mínimo no contienen claves válidas.", "VALIDATION_ERROR");

            if (!obj.TryGetValue("idproducto", out var prodEl)
                || prodEl.ValueKind != JsonValueKind.Number
                || !prodEl.TryGetInt32(out var idProducto)
                || idProducto <= 0)
                return OperationResult<ParametrosAlerta>.Failure("IdProducto es obligatorio y debe ser un entero positivo.", "VALIDATION_ERROR");

            if (!obj.TryGetValue("umbral", out var umbralEl) || umbralEl.ValueKind != JsonValueKind.Number || !umbralEl.TryGetDecimal(out var umbral) || umbral < 0)
                return OperationResult<ParametrosAlerta>.Failure("Umbral es obligatorio y debe ser un número mayor o igual a cero.", "VALIDATION_ERROR");

            int? idDeposito = null;
            if (obj.TryGetValue("iddeposito", out var depEl))
            {
                if (depEl.ValueKind != JsonValueKind.Number || !depEl.TryGetInt32(out var dep) || dep <= 0)
                    return OperationResult<ParametrosAlerta>.Failure("IdDeposito debe ser un entero positivo.", "VALIDATION_ERROR");
                idDeposito = dep;
            }

            return OperationResult<ParametrosAlerta>.SuccessResult(new ParametrosAlerta
            {
                IdProducto = idProducto,
                Umbral = umbral,
                IdDeposito = idDeposito
            });
        }

        private static bool SoloClaves(Dictionary<string, JsonElement> obj, string[] permitidas)
            => obj.Keys.All(k => permitidas.Contains(k, StringComparer.OrdinalIgnoreCase));

        private static bool TryNumero(Dictionary<string, JsonElement> obj, string clave, out double valor)
        {
            valor = 0;
            if (!obj.TryGetValue(clave, out var el) || el.ValueKind != JsonValueKind.Number)
                return false;
            if (!el.TryGetDouble(out valor) || !double.IsFinite(valor))
                return false;
            return true;
        }

        internal static DateTime? ParsearFechaHoraArgentina(string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto))
                return null;
            var valor = texto.Trim();

            var tieneOffset = valor.EndsWith('Z') || valor.EndsWith('z')
                || System.Text.RegularExpressions.Regex.IsMatch(valor, @"[+-]\d{2}:?\d{2}$");
            if (tieneOffset)
            {
                if (!DateTimeOffset.TryParse(valor, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dto))
                    return null;
                return TimeZoneInfo.ConvertTime(dto, ObtenerZonaArgentina()).DateTime;
            }

            if (!DateTime.TryParse(valor, CulturaAr, DateTimeStyles.AllowWhiteSpaces, out var fecha))
                return null;
            return DateTime.SpecifyKind(fecha, DateTimeKind.Unspecified);
        }

        private static TimeZoneInfo ObtenerZonaArgentina()
        {
            foreach (var id in new[] { "America/Argentina/Buenos_Aires", "Argentina Standard Time" })
            {
                try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
                catch (TimeZoneNotFoundException) { }
                catch (InvalidTimeZoneException) { }
            }
            return TimeZoneInfo.Utc;
        }

        internal static OperationResult<List<string>> NormalizarCanales(string? canales)
        {
            var texto = (canales ?? string.Empty).Trim();
            if (texto.Length == 0)
                return OperationResult<List<string>>.Failure("Seleccioná al menos un canal de notificación.", "VALIDATION_ERROR");
            if (texto.Length > MaxCanales)
                return OperationResult<List<string>>.Failure($"Los canales no pueden superar los {MaxCanales} caracteres.", "VALIDATION_ERROR");

            var partes = texto.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var resultado = new List<string>();
            foreach (var parte in partes)
            {
                var canal = parte.ToLowerInvariant();
                if (!CanalesValidos.Contains(canal))
                    return OperationResult<List<string>>.Failure(
                        "Canal inválido. Los canales permitidos son app, email, push y whatsapp.", "VALIDATION_ERROR");
                if (!resultado.Contains(canal))
                    resultado.Add(canal);
            }

            if (resultado.Count == 0)
                return OperationResult<List<string>>.Failure("Seleccioná al menos un canal de notificación.", "VALIDATION_ERROR");

            return OperationResult<List<string>>.SuccessResult(resultado);
        }

        // ============================================================
        // Preferencias
        // ============================================================

        public async Task<OperationResult<List<PreferenciaAlertaDto>>> ListarPreferenciasAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                var prefs = await _unitOfWork.Repository<PreferenciaAlertaUsuario>().Query()
                    .AsNoTracking()
                    .Where(p => p.IdUsuario == _userContext.IdUsuario)
                    .OrderBy(p => p.Canal)
                    .ToListAsync(cancellationToken);
                return OperationResult<List<PreferenciaAlertaDto>>.SuccessResult(prefs.Select(MapearPreferencia).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar preferencias de alertas del usuario {IdUsuario}", _userContext.IdUsuario);
                return OperationResult<List<PreferenciaAlertaDto>>.Failure("No se pudieron obtener las preferencias de alertas.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<PreferenciaAlertaDto>> GuardarPreferenciaAsync(
            PreferenciaAlertaRequest? request,
            CancellationToken cancellationToken = default)
        {
            if (request == null)
                return OperationResult<PreferenciaAlertaDto>.Failure("Los datos de la preferencia son inválidos.", "VALIDATION_ERROR");

            var canal = (request.Canal ?? string.Empty).Trim().ToLowerInvariant();
            if (!CanalesValidos.Contains(canal))
                return OperationResult<PreferenciaAlertaDto>.Failure("Canal inválido. Los canales permitidos son app, email, push y whatsapp.", "VALIDATION_ERROR");

            if (request.HoraSilencioDesde.HasValue != request.HoraSilencioHasta.HasValue)
                return OperationResult<PreferenciaAlertaDto>.Failure("Indicá ambas horas del horario silencioso o ninguna.", "VALIDATION_ERROR");

            if ((request.HoraSilencioDesde.HasValue && (request.HoraSilencioDesde.Value < 0 || request.HoraSilencioDesde.Value > 23))
                || (request.HoraSilencioHasta.HasValue && (request.HoraSilencioHasta.Value < 0 || request.HoraSilencioHasta.Value > 23)))
                return OperationResult<PreferenciaAlertaDto>.Failure("Las horas de silencio deben estar entre 0 y 23.", "VALIDATION_ERROR");

            try
            {
                var repo = _unitOfWork.Repository<PreferenciaAlertaUsuario>();
                var existente = await repo.Query()
                    .FirstOrDefaultAsync(p => p.IdUsuario == _userContext.IdUsuario && p.Canal == canal, cancellationToken);

                if (existente == null)
                {
                    existente = new PreferenciaAlertaUsuario
                    {
                        IdUsuario = _userContext.IdUsuario,
                        Canal = canal,
                        Activo = request.Activo,
                        HoraSilencioDesde = request.HoraSilencioDesde,
                        HoraSilencioHasta = request.HoraSilencioHasta
                    };
                    await repo.AddAsync(existente);
                }
                else
                {
                    existente.Activo = request.Activo;
                    existente.HoraSilencioDesde = request.HoraSilencioDesde;
                    existente.HoraSilencioHasta = request.HoraSilencioHasta;
                }

                await _unitOfWork.SaveAsync();
                return OperationResult<PreferenciaAlertaDto>.SuccessResult(MapearPreferencia(existente));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al guardar preferencia de alertas del usuario {IdUsuario}", _userContext.IdUsuario);
                return OperationResult<PreferenciaAlertaDto>.Failure("No se pudo guardar la preferencia de alertas.", "DATABASE_ERROR");
            }
        }

        private static PreferenciaAlertaDto MapearPreferencia(PreferenciaAlertaUsuario p) => new()
        {
            Id = p.Id,
            Canal = p.Canal,
            Activo = p.Activo,
            HoraSilencioDesde = p.HoraSilencioDesde,
            HoraSilencioHasta = p.HoraSilencioHasta
        };

        // ============================================================
        // Historial y opciones
        // ============================================================

        public async Task<OperationResult<List<AlertaEnviadaDto>>> ListarHistorialAsync(
            int? idRegla = null,
            int take = 100,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var query = _unitOfWork.Repository<AlertaEnviada>().Query().AsNoTracking();
                if (idRegla.HasValue)
                    query = query.Where(a => a.IdRegla == idRegla.Value);

                var tope = Math.Clamp(take, 1, 200);
                var alertas = await query
                    .OrderByDescending(a => a.Id)
                    .Take(tope)
                    .ToListAsync(cancellationToken);

                return OperationResult<List<AlertaEnviadaDto>>.SuccessResult(alertas.Select(a => new AlertaEnviadaDto
                {
                    Id = a.Id,
                    IdRegla = a.IdRegla,
                    Tipo = a.Tipo,
                    ClaveDedupe = a.ClaveDedupe,
                    Canal = a.Canal,
                    Estado = a.Estado,
                    Mensaje = a.Mensaje,
                    IdNotificacion = a.IdNotificacion,
                    FechaEvento = a.FechaEvento,
                    Error = a.Error,
                    Fecha = a.RegistrationDate
                }).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar historial de alertas");
                return OperationResult<List<AlertaEnviadaDto>>.Failure("No se pudo obtener el historial de alertas.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<OpcionesAlertasDto>> ObtenerOpcionesAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                var opciones = new OpcionesAlertasDto
                {
                    Campos = await _unitOfWork.Repository<Campo>().Query()
                        .AsNoTracking()
                        .OrderBy(c => c.Nombre)
                        .Select(c => new CampoOpcionAlerta
                        {
                            Id = c.Id,
                            Nombre = c.Nombre,
                            Latitud = c.Latitud,
                            Longitud = c.Longitud
                        }).ToListAsync(cancellationToken),
                    Lotes = await _unitOfWork.Repository<Lote>().Query()
                        .AsNoTracking()
                        .OrderBy(l => l.Nombre)
                        .Select(l => new LoteOpcionAlerta
                        {
                            Id = l.Id,
                            Nombre = l.Nombre,
                            IdCampo = l.IdCampo
                        }).ToListAsync(cancellationToken),
                    Productos = await _unitOfWork.Repository<Producto>().Query()
                        .AsNoTracking()
                        .OrderBy(p => p.Nombre)
                        .Select(p => new ProductoOpcionAlerta
                        {
                            Id = p.Id,
                            Nombre = p.Nombre,
                            StockMinimo = p.StockMinimo
                        }).ToListAsync(cancellationToken),
                    Depositos = await _unitOfWork.Repository<Deposito>().Query()
                        .AsNoTracking()
                        .OrderBy(d => d.Nombre)
                        .Select(d => new DepositoOpcionAlerta
                        {
                            Id = d.Id,
                            Nombre = d.Nombre
                        }).ToListAsync(cancellationToken)
                };
                return OperationResult<OpcionesAlertasDto>.SuccessResult(opciones);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener opciones de alertas");
                return OperationResult<OpcionesAlertasDto>.Failure("No se pudieron obtener las opciones de alertas.", "DATABASE_ERROR");
            }
        }

        // ============================================================
        // Evaluación
        // ============================================================

        public async Task<OperationResult<List<int>>> ListarLicenciasActivasAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                var ids = await _unitOfWork.Repository<Licencia>().Query()
                    .AsNoTracking()
                    .Where(l => l.Activo)
                    .OrderBy(l => l.Id)
                    .Select(l => l.Id)
                    .ToListAsync(cancellationToken);
                return OperationResult<List<int>>.SuccessResult(ids);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar licencias activas para alertas");
                return OperationResult<List<int>>.Failure("No se pudieron obtener las licencias activas.", "DATABASE_ERROR");
            }
        }

        public Task<OperationResult<ResultadoEvaluacionAlertasDto>> EvaluarAsync(
            int idLicencia,
            DateTime? fecha = null,
            CancellationToken cancellationToken = default)
            => EvaluarLicenciaAsync(idLicencia, fecha, cancellationToken);

        public async Task<OperationResult<ResultadoEvaluacionAlertasDto>> EvaluarMiLicenciaAsync(CancellationToken cancellationToken = default)
        {
            if (!_userContext.IdLicencia.HasValue)
                return OperationResult<ResultadoEvaluacionAlertasDto>.Failure("No hay una licencia activa para evaluar.", "VALIDATION_ERROR");
            return await EvaluarLicenciaAsync(_userContext.IdLicencia.Value, null, cancellationToken);
        }

        public async Task<OperationResult<ResultadoEvaluacionAlertasDto>> EvaluarLicenciaAsync(
            int idLicencia,
            DateTime? fecha = null,
            CancellationToken cancellationToken = default)
        {
            if (idLicencia <= 0)
                return OperationResult<ResultadoEvaluacionAlertasDto>.Failure("La licencia es inválida.", "VALIDATION_ERROR");

            var ahora = fecha ?? TimeHelper.GetArgentinaTime();
            var resultado = new ResultadoEvaluacionAlertasDto { IdLicencia = idLicencia };

            try
            {
                // Scope de sistema acotado a la evaluación de esta licencia; todas
                // las consultas de tenant filtran explícitamente por IdLicencia.
                using var _ = _tenantAccessor.BeginSystemScope("evaluación de alertas por licencia");

                var licencia = await _unitOfWork.Repository<Licencia>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(l => l.Id == idLicencia, cancellationToken);
                if (licencia == null)
                    return OperationResult<ResultadoEvaluacionAlertasDto>.Failure("No se encontró la licencia.", "NOT_FOUND");
                if (!licencia.Activo)
                    return OperationResult<ResultadoEvaluacionAlertasDto>.SuccessResult(resultado);

                var reglas = await _unitOfWork.Repository<ReglaAlerta>().Query()
                    .AsNoTracking()
                    .Where(r => r.IdLicencia == idLicencia && r.Activa)
                    .OrderBy(r => r.Id)
                    .ToListAsync(cancellationToken);
                resultado.ReglasEvaluadas = reglas.Count;
                if (reglas.Count == 0)
                    return OperationResult<ResultadoEvaluacionAlertasDto>.SuccessResult(resultado);

                var campos = await _unitOfWork.Repository<Campo>().Query()
                    .AsNoTracking()
                    .Where(c => c.IdLicencia == idLicencia)
                    .ToListAsync(cancellationToken);
                var camposPorId = campos.ToDictionary(c => c.Id);
                var lotes = await _unitOfWork.Repository<Lote>().Query()
                    .AsNoTracking()
                    .Where(l => l.IdLicencia == idLicencia)
                    .ToListAsync(cancellationToken);
                var lotesPorId = lotes.ToDictionary(l => l.Id);
                var usuarios = await _unitOfWork.Repository<Usuario>().Query()
                    .AsNoTracking()
                    .Where(u => u.IdLicencia == idLicencia)
                    .ToListAsync(cancellationToken);
                var preferencias = await _unitOfWork.Repository<PreferenciaAlertaUsuario>().Query()
                    .AsNoTracking()
                    .Where(p => p.IdLicencia == idLicencia)
                    .ToListAsync(cancellationToken);

                // Pronóstico agrupado por campo/coordenada: una llamada por campo.
                var forecasts = new Dictionary<int, (Campo Campo, OpenMeteoResponse? Resp, bool Fallo)>();
                foreach (var regla in reglas.Where(r => EsReglaClima(r.Tipo)))
                {
                    var campo = ResolverCampo(regla, camposPorId, lotesPorId);
                    if (campo == null || !campo.Latitud.HasValue || !campo.Longitud.HasValue)
                        continue;
                    if (forecasts.ContainsKey(campo.Id))
                        continue;

                    OpenMeteoResponse? resp = null;
                    var fallo = false;
                    try
                    {
                        resp = _openMeteo == null
                            ? null
                            : await _openMeteo.ObtenerPronosticoAlertasAsync(campo.Latitud, campo.Longitud, cancellationToken);
                        fallo = resp == null;
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Error al obtener pronóstico de alertas para el campo {IdCampo}", campo.Id);
                        fallo = true;
                    }
                    forecasts[campo.Id] = (campo, resp, fallo);
                }

                foreach (var regla in reglas)
                {
                    try
                    {
                        var parametrosResult = ParsearParametros(regla.Tipo, regla.ParametrosJson);
                        if (!parametrosResult.Success)
                        {
                            resultado.Errores.Add($"Regla {regla.Id}: parámetros inválidos.");
                            continue;
                        }
                        var parametros = parametrosResult.Data!;
                        var campo = ResolverCampo(regla, camposPorId, lotesPorId);
                        var lote = regla.IdLote.HasValue && lotesPorId.TryGetValue(regla.IdLote.Value, out var l) ? l : null;
                        var ubicacion = DescribirUbicacion(campo, lote);

                        List<EventoAlerta> eventos;
                        if (EsReglaClima(regla.Tipo))
                        {
                            if (campo == null || !campo.Latitud.HasValue || !campo.Longitud.HasValue
                                || !forecasts.TryGetValue(campo.Id, out var fc)
                                || fc.Fallo || fc.Resp == null)
                            {
                                resultado.OmitidasPorClima++;
                                continue;
                            }

                            eventos = CrearEventosClima(regla, parametros, fc.Resp, ubicacion, ahora.Date);
                            if (eventos == null)
                            {
                                resultado.OmitidasPorClima++;
                                continue;
                            }
                        }
                        else if (regla.Tipo == TipoAlerta.Recordatorio)
                        {
                            eventos = CrearEventosRecordatorio(regla, parametros, ubicacion, ahora);
                        }
                        else
                        {
                            eventos = await CrearEventosStockAsync(regla, parametros, ubicacion, idLicencia, ahora, cancellationToken);
                        }

                        resultado.EventosDetectados += eventos.Count;
                        foreach (var evento in eventos)
                            await ProcesarEventoAsync(regla, licencia, evento, usuarios, preferencias, ahora, resultado, cancellationToken);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error al evaluar la regla de alerta {IdRegla}", regla.Id);
                        resultado.Errores.Add($"Regla {regla.Id}: error de evaluación.");
                    }
                }

                return OperationResult<ResultadoEvaluacionAlertasDto>.SuccessResult(resultado);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al evaluar alertas de la licencia {IdLicencia}", idLicencia);
                return OperationResult<ResultadoEvaluacionAlertasDto>.Failure("No se pudieron evaluar las alertas.", "DATABASE_ERROR");
            }
        }

        private static bool EsReglaClima(TipoAlerta tipo)
            => tipo == TipoAlerta.Helada || tipo == TipoAlerta.Lluvia || tipo == TipoAlerta.VentanaAplicacion;

        private static Campo? ResolverCampo(
            ReglaAlerta regla,
            Dictionary<int, Campo> campos,
            Dictionary<int, Lote> lotes)
        {
            if (regla.IdCampo.HasValue && campos.TryGetValue(regla.IdCampo.Value, out var porId))
                return porId;
            if (regla.IdLote.HasValue && lotes.TryGetValue(regla.IdLote.Value, out var lote)
                && campos.TryGetValue(lote.IdCampo, out var porLote))
                return porLote;
            return null;
        }

        private static string DescribirUbicacion(Campo? campo, Lote? lote)
        {
            if (campo != null && lote != null)
                return $"{campo.Nombre} / {lote.Nombre}";
            if (campo != null)
                return campo.Nombre;
            if (lote != null)
                return lote.Nombre;
            return "tu licencia";
        }

        internal sealed class EventoAlerta
        {
            public DateTime FechaEvento { get; init; }
            public string ClaveDedupe { get; init; } = string.Empty;
            public string Titulo { get; init; } = string.Empty;
            public string Mensaje { get; init; } = string.Empty;
        }

        private static List<EventoAlerta>? CrearEventosClima(
            ReglaAlerta regla,
            ParametrosAlerta parametros,
            OpenMeteoResponse resp,
            string ubicacion,
            DateTime hoy)
        {
            var daily = resp.Daily;
            if (daily?.Time == null || daily.Time.Count == 0)
                return null;

            if (regla.Tipo == TipoAlerta.Helada && daily.Temperature2mMin == null)
                return null;
            if (regla.Tipo == TipoAlerta.Lluvia && daily.PrecipitationSum == null && daily.PrecipitationProbabilityMax == null)
                return null;
            if (regla.Tipo == TipoAlerta.VentanaAplicacion
                && (daily.WindSpeed10mMax == null || daily.PrecipitationSum == null || resp.Hourly == null))
                return null;

            var eventos = new List<EventoAlerta>();

            for (var i = 0; i < daily.Time.Count; i++)
            {
                if (!DateOnly.TryParseExact(daily.Time[i], "yyyy-MM-dd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var fechaDateOnly))
                    continue;

                var fecha = fechaDateOnly.ToDateTime(TimeOnly.MinValue);
                if (fecha < hoy.Date)
                    continue;

                var claveFecha = fecha.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                switch (regla.Tipo)
                {
                    case TipoAlerta.Helada:
                    {
                        if (i >= daily.Temperature2mMin!.Count)
                            continue;
                        var tmin = daily.Temperature2mMin[i];
                        if (!double.IsFinite(tmin) || tmin > parametros.TemperaturaMinimaC!.Value)
                            continue;

                        eventos.Add(new EventoAlerta
                        {
                            FechaEvento = fecha,
                            ClaveDedupe = $"regla:{regla.Id}:helada:{claveFecha}",
                            Titulo = "Alerta de helada",
                            Mensaje = $"Helada prevista en {ubicacion}: mínima {Formatear(tmin)} °C el {fecha.ToString("dd/MM/yyyy", CulturaAr)} (umbral {Formatear(parametros.TemperaturaMinimaC.Value)} °C)."
                        });
                        break;
                    }
                    case TipoAlerta.Lluvia:
                    {
                        double? mm = i < (daily.PrecipitationSum?.Count ?? 0) ? daily.PrecipitationSum![i] : null;
                        double? prob = i < (daily.PrecipitationProbabilityMax?.Count ?? 0) ? daily.PrecipitationProbabilityMax![i] : null;

                        var porMm = mm.HasValue && double.IsFinite(mm.Value)
                                    && parametros.LluviaAcumuladaMm.HasValue
                                    && mm.Value >= parametros.LluviaAcumuladaMm.Value;
                        var porProb = prob.HasValue && double.IsFinite(prob.Value)
                                      && parametros.ProbabilidadMinima.HasValue
                                      && prob.Value >= parametros.ProbabilidadMinima.Value;
                        if (!porMm && !porProb)
                            continue;

                        var detalle = porMm
                            ? $"{Formatear(mm!.Value)} mm acumulados"
                            : $"{Formatear(prob!.Value)}% de probabilidad";
                        eventos.Add(new EventoAlerta
                        {
                            FechaEvento = fecha,
                            ClaveDedupe = $"regla:{regla.Id}:lluvia:{claveFecha}",
                            Titulo = "Alerta de lluvia",
                            Mensaje = $"Lluvia prevista en {ubicacion}: {detalle} el {fecha.ToString("dd/MM/yyyy", CulturaAr)}."
                        });
                        break;
                    }
                    case TipoAlerta.VentanaAplicacion:
                    {
                        if (i >= daily.WindSpeed10mMax!.Count || i >= daily.PrecipitationSum!.Count)
                            continue;

                        var viento = daily.WindSpeed10mMax[i];
                        var lluvia = daily.PrecipitationSum[i];
                        if (!double.IsFinite(viento) || !double.IsFinite(lluvia))
                            continue;
                        if (viento > parametros.VientoMaxKmH!.Value || lluvia > parametros.LluviaMaxMm!.Value)
                            continue;

                        var deltaT = CalcularDeltaTDiario(resp.Hourly, fecha);
                        if (!deltaT.HasValue)
                            continue;
                        if (deltaT.Value < parametros.DeltaTMin!.Value || deltaT.Value > parametros.DeltaTMax!.Value)
                            continue;

                        eventos.Add(new EventoAlerta
                        {
                            FechaEvento = fecha,
                            ClaveDedupe = $"regla:{regla.Id}:ventana:{claveFecha}",
                            Titulo = "Ventana de aplicación favorable",
                            Mensaje = $"Ventana de aplicación favorable en {ubicacion} el {fecha.ToString("dd/MM/yyyy", CulturaAr)}: viento {Formatear(viento)} km/h, ΔT {Formatear(deltaT.Value)} °C, lluvia {Formatear(lluvia)} mm."
                        });
                        break;
                    }
                }
            }

            return eventos;
        }

        private static List<EventoAlerta> CrearEventosRecordatorio(
            ReglaAlerta regla,
            ParametrosAlerta parametros,
            string ubicacion,
            DateTime ahora)
        {
            var eventos = new List<EventoAlerta>();
            if (!parametros.FechaHora.HasValue || ahora < parametros.FechaHora.Value)
                return eventos;

            var fecha = parametros.FechaHora.Value;
            eventos.Add(new EventoAlerta
            {
                FechaEvento = fecha,
                ClaveDedupe = $"regla:{regla.Id}:recordatorio:{fecha:yyyyMMddHHmm}",
                Titulo = "Recordatorio",
                Mensaje = $"{parametros.Mensaje} ({ubicacion})."
            });
            return eventos;
        }

        private async Task<List<EventoAlerta>> CrearEventosStockAsync(
            ReglaAlerta regla,
            ParametrosAlerta parametros,
            string ubicacion,
            int idLicencia,
            DateTime ahora,
            CancellationToken cancellationToken)
        {
            var eventos = new List<EventoAlerta>();
            var idProducto = parametros.IdProducto!.Value;
            var producto = await _unitOfWork.Repository<Producto>().Query()
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.IdLicencia == idLicencia && p.Id == idProducto, cancellationToken);
            if (producto == null)
                return eventos;

            var stockQuery = _unitOfWork.Repository<StockProductoDeposito>().Query()
                .AsNoTracking()
                .Where(s => s.IdLicencia == idLicencia && s.IdProducto == idProducto);
            if (parametros.IdDeposito.HasValue)
                stockQuery = stockQuery.Where(s => s.IdDeposito == parametros.IdDeposito.Value);

            var stock = await stockQuery.SumAsync(s => (decimal?)s.Cantidad, cancellationToken) ?? 0m;
            if (stock > parametros.Umbral!.Value)
                return eventos;

            var fecha = ahora.Date;
            eventos.Add(new EventoAlerta
            {
                FechaEvento = fecha,
                ClaveDedupe = $"regla:{regla.Id}:stock:{idProducto}:{fecha:yyyyMMdd}",
                Titulo = "Alerta de stock mínimo",
                Mensaje = $"Stock bajo en {ubicacion}: {producto.Nombre} tiene {FormatearDecimal(stock)} (umbral {FormatearDecimal(parametros.Umbral.Value)})."
            });
            return eventos;
        }

        // ============================================================
        // Envío por canales, dedupe y preferencias
        // ============================================================

        private sealed class CanalResultado
        {
            public EstadoAlertaEnviada Estado { get; init; }
            public int? IdNotificacion { get; init; }
            public string? Error { get; init; }
        }

        private async Task ProcesarEventoAsync(
            ReglaAlerta regla,
            Licencia licencia,
            EventoAlerta evento,
            List<Usuario> usuarios,
            List<PreferenciaAlertaUsuario> preferencias,
            DateTime ahora,
            ResultadoEvaluacionAlertasDto resultado,
            CancellationToken cancellationToken)
        {
            var idLicencia = licencia.Id;
            var canalesResult = NormalizarCanales(regla.Canales);
            if (!canalesResult.Success)
            {
                resultado.Errores.Add($"Regla {regla.Id}: canales inválidos.");
                return;
            }

            var destinatariosBase = ObtenerDestinatarios(idLicencia, regla.IdUsuarioCreador, usuarios);

            foreach (var canal in canalesResult.Data!)
            {
                var existenteAlerta = await _unitOfWork.Repository<AlertaEnviada>().Query()
                    .FirstOrDefaultAsync(a => a.IdLicencia == idLicencia
                                           && a.ClaveDedupe == evento.ClaveDedupe
                                           && a.Canal == canal, cancellationToken);
                if (existenteAlerta != null && existenteAlerta.Estado == EstadoAlertaEnviada.Enviada)
                {
                    resultado.Duplicadas++;
                    continue;
                }

                // Un envío previo con Error/Omitida no debe bloquear el reintento.
                if (existenteAlerta != null)
                {
                    _unitOfWork.Context.Remove(existenteAlerta);
                    await _unitOfWork.SaveAsync();
                }

                var permitidos = FiltrarPorPreferencias(destinatariosBase, preferencias, canal, ahora);
                CanalResultado envio;
                if (destinatariosBase.Count == 0)
                    envio = Omitida("No hay destinatarios activos para la alerta.");
                else if (permitidos.Count == 0)
                    envio = Omitida("Los destinatarios deshabilitaron el canal o están en horario silencioso.");
                else
                    envio = await EnviarPorCanalAsync(canal, regla, licencia, evento, permitidos, ahora, cancellationToken);

                var alerta = new AlertaEnviada
                {
                    IdLicencia = idLicencia,
                    IdRegla = regla.Id,
                    Tipo = regla.Tipo,
                    ClaveDedupe = evento.ClaveDedupe,
                    Canal = canal,
                    Estado = envio.Estado,
                    Mensaje = Recortar(evento.Mensaje, MaxMensajeAlerta),
                    IdNotificacion = envio.IdNotificacion,
                    FechaEvento = evento.FechaEvento,
                    Error = envio.Error == null ? null : Recortar(envio.Error, MaxErrorAlerta)
                };

                await RegistrarAlertaAsync(alerta, resultado);
            }
        }

        private static CanalResultado Omitida(string motivo)
            => new() { Estado = EstadoAlertaEnviada.Omitida, Error = motivo };

        private async Task RegistrarAlertaAsync(AlertaEnviada alerta, ResultadoEvaluacionAlertasDto resultado)
        {
            try
            {
                await _unitOfWork.Repository<AlertaEnviada>().AddAsync(alerta);
                await _unitOfWork.SaveAsync();

                if (alerta.Estado == EstadoAlertaEnviada.Enviada)
                    resultado.AlertasEnviadas++;
                else if (alerta.Estado == EstadoAlertaEnviada.Omitida)
                    resultado.Omitidas++;
            }
            catch (DbUpdateException ex) when (EsColisionDedupe(ex))
            {
                DescartarEntidad(alerta);
                resultado.Duplicadas++;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al registrar alerta enviada para la regla {IdRegla} y canal {Canal}", alerta.IdRegla, alerta.Canal);
                DescartarEntidad(alerta);
                resultado.Errores.Add($"No se pudo registrar la alerta {alerta.ClaveDedupe}/{alerta.Canal}.");
            }
        }

        private void DescartarEntidad<T>(T entidad) where T : class
        {
            try
            {
                var entry = _unitOfWork.Context.Entry(entidad);
                if (entry.State != EntityState.Detached)
                    entry.State = EntityState.Detached;
            }
            catch
            {
                // La entidad pudo haberse descartado al fallar el Save.
            }
        }

        private static bool EsColisionDedupe(DbUpdateException ex)
        {
            var mensaje = ex.InnerException?.Message ?? ex.Message;
            return mensaje.Contains("UX_AlertasEnviadas_IdLicencia_ClaveDedupe_Canal", StringComparison.OrdinalIgnoreCase)
                || mensaje.Contains("duplicate key", StringComparison.OrdinalIgnoreCase)
                || mensaje.Contains("UNIQUE constraint", StringComparison.OrdinalIgnoreCase);
        }

        private static List<Usuario> ObtenerDestinatarios(int idLicencia, int idCreador, List<Usuario> usuarios)
        {
            var creador = usuarios.FirstOrDefault(u => u.Id == idCreador
                                                    && u.IdLicencia == idLicencia
                                                    && u.Activo);
            if (creador != null)
                return new List<Usuario> { creador };

            return usuarios
                .Where(u => u.IdLicencia == idLicencia && u.Activo && u.Rol == Roles.Administrador)
                .OrderBy(u => u.Id)
                .ToList();
        }

        internal static List<Usuario> FiltrarPorPreferencias(
            List<Usuario> usuarios,
            List<PreferenciaAlertaUsuario> preferencias,
            string canal,
            DateTime ahora)
        {
            var hora = ahora.Hour;
            return usuarios.Where(u =>
            {
                var pref = preferencias.FirstOrDefault(p =>
                    p.IdUsuario == u.Id
                    && string.Equals(p.Canal, canal, StringComparison.OrdinalIgnoreCase));
                if (pref == null)
                    return true;
                if (!pref.Activo)
                    return false;
                return !EnHorarioSilencio(pref, hora);
            }).ToList();
        }

        internal static bool EnHorarioSilencio(PreferenciaAlertaUsuario preferencia, int hora)
        {
            if (!preferencia.HoraSilencioDesde.HasValue || !preferencia.HoraSilencioHasta.HasValue)
                return false;

            var desde = preferencia.HoraSilencioDesde.Value;
            var hasta = preferencia.HoraSilencioHasta.Value;
            if (desde == hasta)
                return false;
            if (desde < hasta)
                return hora >= desde && hora < hasta;
            return hora >= desde || hora < hasta;
        }

        private async Task<CanalResultado> EnviarPorCanalAsync(
            string canal,
            ReglaAlerta regla,
            Licencia licencia,
            EventoAlerta evento,
            List<Usuario> destinatarios,
            DateTime ahora,
            CancellationToken cancellationToken)
        {
            return canal switch
            {
                "app" => await EnviarAppAsync(regla, licencia.Id, evento, destinatarios, ahora),
                "email" => await EnviarEmailAsync(regla, licencia.Id, evento, destinatarios, cancellationToken),
                "push" => await EnviarPushAsync(regla, licencia.Id, evento, destinatarios, ahora, cancellationToken),
                "whatsapp" => await EnviarWhatsAppAsync(regla, licencia, evento, destinatarios, ahora, cancellationToken),
                _ => Omitida("Canal no soportado.")
            };
        }

        private async Task<CanalResultado> EnviarAppAsync(
            ReglaAlerta regla,
            int idLicencia,
            EventoAlerta evento,
            List<Usuario> destinatarios,
            DateTime ahora)
        {
            try
            {
                var repo = _unitOfWork.Repository<Notificacion>();
                var creadas = new List<Notificacion>();
                foreach (var usuario in destinatarios)
                {
                    var referencia = ahora.AddTicks(Interlocked.Increment(ref _secuenciaNotificacion));
                    var notificacion = new Notificacion
                    {
                        IdLicencia = idLicencia,
                        IdUsuario = usuario.Id,
                        Tipo = TipoNotificacion.Alerta,
                        FechaReferencia = referencia,
                        Mensaje = Recortar(evento.Mensaje, 500),
                        Leida = false
                    };
                    await repo.AddAsync(notificacion);
                    creadas.Add(notificacion);
                }

                await _unitOfWork.SaveAsync();
                return new CanalResultado
                {
                    Estado = EstadoAlertaEnviada.Enviada,
                    IdNotificacion = creadas.FirstOrDefault()?.Id
                };
            }
            catch (DbUpdateException ex)
            {
                _logger.LogWarning(ex, "Colisión al crear notificación de alerta para la regla {IdRegla}", regla.Id);
                foreach (var entry in _unitOfWork.Context.ChangeTracker.Entries<Notificacion>()
                             .Where(e => e.State == EntityState.Added).ToList())
                {
                    entry.State = EntityState.Detached;
                }
                return new CanalResultado
                {
                    Estado = EstadoAlertaEnviada.Error,
                    Error = "No se pudo crear la notificación in-app."
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al crear notificación in-app para la regla {IdRegla}", regla.Id);
                return new CanalResultado
                {
                    Estado = EstadoAlertaEnviada.Error,
                    Error = "No se pudo crear la notificación in-app."
                };
            }
        }

        private async Task<CanalResultado> EnviarEmailAsync(
            ReglaAlerta regla,
            int idLicencia,
            EventoAlerta evento,
            List<Usuario> destinatarios,
            CancellationToken cancellationToken)
        {
            if (_emailService == null)
                return Omitida("Servicio de email no configurado.");

            var conEmail = destinatarios.Where(u => !string.IsNullOrWhiteSpace(u.Email)).ToList();
            if (conEmail.Count == 0)
                return Omitida("Los destinatarios no tienen email configurado.");

            var asunto = evento.Titulo;
            var referencia = $"Alerta:{regla.Id}:{evento.ClaveDedupe}";
            var marcaEmail = await ResolverMarcaEmailAsync(idLicencia, cancellationToken);
            var enviados = 0;
            string? primerError = null;

            foreach (var usuario in conEmail)
            {
                try
                {
                    await _emailService.EnviarAvisoSuscripcionAsync(
                        usuario.Email.Trim(),
                        usuario.Nombre,
                        asunto,
                        evento.Mensaje,
                        referencia,
                        marcaEmail);
                    enviados++;
                }
                catch (Exception ex)
                {
                    primerError ??= ex.Message;
                    _logger.LogWarning(ex, "No se pudo enviar email de alerta al usuario {IdUsuario}", usuario.Id);
                }
            }

            if (enviados > 0)
                return new CanalResultado { Estado = EstadoAlertaEnviada.Enviada };

            return new CanalResultado
            {
                Estado = EstadoAlertaEnviada.Error,
                Error = primerError ?? "No se pudo enviar el email de la alerta."
            };
        }

        /// <summary>
        /// Resuelve en servidor la marca de email de la licencia evaluada. Corre
        /// dentro del system scope acotado de la evaluación y cae a RindeCampo
        /// (null) ante cualquier error para no bloquear el envío de la alerta.
        /// </summary>
        private async Task<MarcaEmailDto?> ResolverMarcaEmailAsync(int idLicencia, CancellationToken cancellationToken)
        {
            try
            {
                var licencia = await _unitOfWork.Repository<Licencia>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(l => l.Id == idLicencia, cancellationToken);
                if (licencia == null)
                    return null;

                var marca = await MarcaAsesorResolucion.ResolverMarcaEfectivaAsync(
                    _unitOfWork, licencia, null, cancellationToken);
                return EmailMarcaHelper.CrearDesdeMarca(marca);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex,
                    "No se pudo resolver la marca de email para la licencia {IdLicencia}; se usa RindeCampo.",
                    idLicencia);
                return null;
            }
        }

        private async Task<CanalResultado> EnviarPushAsync(
            ReglaAlerta regla,
            int idLicencia,
            EventoAlerta evento,
            List<Usuario> destinatarios,
            DateTime ahora,
            CancellationToken cancellationToken)
        {
            if (_webPushSender == null)
                return Omitida("Servicio Web Push no configurado.");

            var idsUsuarios = destinatarios.Select(u => u.Id).ToList();
            var suscripciones = await _unitOfWork.Repository<SuscripcionPush>().Query()
                .Where(s => s.IdLicencia == idLicencia
                         && s.Activa
                         && idsUsuarios.Contains(s.IdUsuario))
                .ToListAsync(cancellationToken);
            if (suscripciones.Count == 0)
                return Omitida("No hay suscripciones push activas para los destinatarios.");

            var exitos = 0;
            var omitidos = 0;
            var expiradas = 0;
            string? primerError = null;
            var bajaAplicada = false;

            foreach (var suscripcion in suscripciones)
            {
                var envio = await _webPushSender.EnviarAsync(
                    suscripcion, evento.Titulo, evento.Mensaje, "/Alertas/Index", cancellationToken);
                if (envio.Exito)
                {
                    exitos++;
                    continue;
                }

                if (envio.SuscripcionExpirada)
                {
                    suscripcion.Activa = false;
                    suscripcion.FechaBaja = ahora;
                    expiradas++;
                    bajaAplicada = true;
                    primerError ??= envio.Error ?? "La suscripción push expiró.";
                    continue;
                }

                if (envio.Omitido)
                {
                    omitidos++;
                    primerError ??= envio.Error;
                    continue;
                }

                primerError ??= envio.Error ?? "No se pudo enviar la notificación push.";
            }

            if (bajaAplicada)
                await _unitOfWork.SaveAsync();

            if (exitos > 0)
                return new CanalResultado { Estado = EstadoAlertaEnviada.Enviada };

            if (omitidos == suscripciones.Count)
                return new CanalResultado { Estado = EstadoAlertaEnviada.Omitida, Error = primerError ?? "Web Push omitido." };

            return new CanalResultado
            {
                Estado = EstadoAlertaEnviada.Error,
                Error = primerError ?? (expiradas > 0
                    ? "La suscripción push expiró o ya no existe."
                    : "No se pudo enviar la notificación push.")
            };
        }

        private async Task<CanalResultado> EnviarWhatsAppAsync(
            ReglaAlerta regla,
            Licencia licencia,
            EventoAlerta evento,
            List<Usuario> destinatarios,
            DateTime ahora,
            CancellationToken cancellationToken)
        {
            if (!await PlanCapacidades.PermiteWhatsAppAsync(_unitOfWork, licencia))
                return Omitida("El plan actual no permite WhatsApp.");

            var cupo = await PlanCapacidades.CupoWhatsAppMesAsync(_unitOfWork, licencia);
            if (cupo.HasValue)
            {
                if (cupo.Value <= 0)
                    return Omitida("El plan actual no tiene cupo de WhatsApp.");

                var periodo = ahora.ToString("yyyyMM", CultureInfo.InvariantCulture);
                var usado = await _unitOfWork.Repository<ConsumoServicio>().Query()
                    .AsNoTracking()
                    .Where(c => c.IdLicencia == licencia.Id
                             && c.Servicio == "WhatsApp"
                             && c.Periodo == periodo)
                    .SumAsync(c => (int?)c.Cantidad, cancellationToken) ?? 0;
                if (usado >= cupo.Value)
                    return Omitida("Cupo mensual de WhatsApp agotado.");
            }

            if (_whatsAppSender == null)
                return Omitida("Canal WhatsApp no configurado.");

            // Sólo destinatarios con vínculo WhatsApp verificado y teléfono normalizado.
            var vinculos = await _unitOfWork.Repository<VinculoWhatsApp>().Query()
                .AsNoTracking()
                .Where(v => v.IdLicencia == licencia.Id
                         && v.Activo
                         && v.Estado == EstadoVinculoWhatsApp.Verificado)
                .ToListAsync(cancellationToken);
            var telefonoPorUsuario = vinculos
                .GroupBy(v => v.IdUsuario)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(v => v.Id).First().TelefonoNormalizado);

            var conTelefono = destinatarios
                .Where(u => telefonoPorUsuario.ContainsKey(u.Id))
                .Select(u => new { Usuario = u, Telefono = telefonoPorUsuario[u.Id] })
                .Where(x => !string.IsNullOrWhiteSpace(x.Telefono))
                .ToList();
            if (conTelefono.Count == 0)
                return Omitida("Los destinatarios no tienen un vínculo de WhatsApp verificado.");

            var exitos = 0;
            string? primerError = null;
            foreach (var item in conTelefono)
            {
                try
                {
                    var envio = await _whatsAppSender.EnviarAsync(item.Telefono, evento.Mensaje, cancellationToken);
                    if (envio.Success)
                    {
                        exitos++;
                        if (_consumoServicio != null)
                            await _consumoServicio.RegistrarAsync("WhatsApp", 1, fecha: ahora);
                    }
                    else
                        primerError ??= envio.ErrorMessage;
                }
                catch (Exception ex)
                {
                    primerError ??= ex.Message;
                    _logger.LogWarning(ex, "No se pudo enviar WhatsApp de alerta al usuario {IdUsuario}", item.Usuario.Id);
                }
            }

            if (exitos > 0)
                return new CanalResultado { Estado = EstadoAlertaEnviada.Enviada };

            return new CanalResultado
            {
                Estado = EstadoAlertaEnviada.Error,
                Error = primerError ?? "No se pudo enviar el WhatsApp de la alerta."
            };
        }

        // ============================================================
        // Helpers de cálculo y formato
        // ============================================================

        internal static double CalcularDeltaT(double temperaturaC, double humedadRelativa)
        {
            var rh = Math.Clamp(humedadRelativa, 0, 100);
            var tw = temperaturaC * Math.Atan(0.151977 * Math.Sqrt(rh + 8.313659))
                + Math.Atan(temperaturaC + rh)
                - Math.Atan(rh - 1.676331)
                + 0.00391838 * Math.Pow(rh, 1.5) * Math.Atan(0.023101 * rh)
                - 4.686035;
            var deltaT = temperaturaC - tw;
            return double.IsFinite(deltaT) ? Math.Max(0, deltaT) : 0;
        }

        internal static double? CalcularDeltaTDiario(OpenMeteoHourly? hourly, DateTime dia)
        {
            if (hourly?.Time == null || hourly.Temperature2m == null || hourly.RelativeHumidity2m == null)
                return null;

            var suma = 0d;
            var cantidad = 0;
            for (var i = 0; i < hourly.Time.Count; i++)
            {
                if (i >= hourly.Temperature2m.Count || i >= hourly.RelativeHumidity2m.Count)
                    continue;
                if (!DateTime.TryParse(hourly.Time[i], CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha))
                    continue;
                if (fecha.Date != dia.Date || fecha.Hour < 6 || fecha.Hour > 20)
                    continue;

                var temp = hourly.Temperature2m[i];
                var humedad = hourly.RelativeHumidity2m[i];
                if (!temp.HasValue || !humedad.HasValue || !double.IsFinite(temp.Value) || !double.IsFinite(humedad.Value))
                    continue;

                suma += CalcularDeltaT(temp.Value, humedad.Value);
                cantidad++;
            }

            return cantidad > 0 ? suma / cantidad : null;
        }

        private static string Formatear(double valor)
            => valor.ToString("0.#", CulturaAr);

        private static string FormatearDecimal(decimal valor)
            => valor.ToString("0.##", CulturaAr);

        private static string Recortar(string? texto, int max)
        {
            var valor = texto ?? string.Empty;
            return valor.Length <= max ? valor : valor[..max];
        }
    }
}
