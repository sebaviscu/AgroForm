using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.IA;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Asistente IA acotado: sólo resuelve intenciones whitelist con consultas
    /// determinísticas sobre los datos de la licencia activa y la campaña
    /// activa. No ejecuta acciones, no arma SQL libre y nunca devuelve datos de
    /// otra licencia. Respeta PermiteIA y CupoIAMes de ConsumoServicio.
    /// </summary>
    public class AsistenteIAService : IAsistenteIAService
    {
        public const int MaxPregunta = 500;
        private const int TimeoutPorDefecto = 10;

        private static readonly IntencionAsistente[] Whitelist =
        {
            IntencionAsistente.GastoPorLote,
            IntencionAsistente.ResumenCampania,
            IntencionAsistente.QueFaltaCargar,
            IntencionAsistente.StockBajo,
            IntencionAsistente.VentasMargen,
            IntencionAsistente.Desconocida
        };

        private static readonly string[] SugerenciasBase =
        {
            "¿Cuánto gasté en el lote 3?",
            "Resumen de campaña",
            "¿Qué falta cargar esta campaña?",
            "¿Qué productos tienen stock bajo?",
            "Ventas y margen de la campaña"
        };

        private static readonly Regex RegexInyeccion = new(
            @"\b(?:ignora|ignorar|ignore|olvida|olvidar|instrucciones|system\s*prompt|prompt\s+del\s+sistema|" +
            @"drop\s+table|delete\s+from|update\s+\w+\s+set|insert\s+into|union\s+select|select\s+\*|" +
            @"ejecuta|ejecutar|borra|borrar|elimina|eliminar|desactiva|desactivar|hazme\s+admin|dame\s+acceso|cambia\s+el\s+precio)\b",
            RegexOptions.Compiled);

        private readonly IUnitOfWork _unitOfWork;
        private readonly ILogger<AsistenteIAService> _logger;
        private readonly IUserContext _userContext;
        private readonly IDocumentoIAProviderService _iaProvider;
        private readonly IConfiguration _configuration;
        private readonly ITenantScopeAccessor? _tenantAccessor;
        private readonly bool _habilitado;
        private readonly int _timeoutSeconds;

        public AsistenteIAService(
            IUnitOfWork unitOfWork,
            ILogger<AsistenteIAService> logger,
            IUserContext userContext,
            IConfiguration configuration,
            IDocumentoIAProviderService iaProvider,
            ITenantScopeAccessor? tenantAccessor = null)
        {
            _unitOfWork = unitOfWork;
            _logger = logger;
            _userContext = userContext;
            _iaProvider = iaProvider;
            _configuration = configuration;
            _tenantAccessor = tenantAccessor;

            _habilitado = configuration.GetValue<bool?>("AsistenteIA:Habilitado") ?? true;
            _timeoutSeconds = LeerEnteroPositivo(configuration["AsistenteIA:TimeoutSeconds"], TimeoutPorDefecto);
        }

        public bool Habilitado => _habilitado;
        public int TimeoutSeconds => _timeoutSeconds;

        public static string NormalizarTexto(string? valor)
            => Fase2DocumentoTipos.NormalizarTexto(valor);

        public static bool EsIntentoInyeccion(string? pregunta)
        {
            var normalizado = NormalizarTexto(pregunta);
            return normalizado.Length > 0 && RegexInyeccion.IsMatch(normalizado);
        }

        public static IntencionAsistente DetectarIntencion(string? pregunta)
        {
            if (string.IsNullOrWhiteSpace(pregunta))
                return IntencionAsistente.Desconocida;

            var n = NormalizarTexto(pregunta);
            if (n.Length == 0 || EsIntentoInyeccion(n))
                return IntencionAsistente.Desconocida;

            var puntajes = new Dictionary<IntencionAsistente, int>();

            void Sumar(IntencionAsistente intencion, int puntos)
            {
                puntajes[intencion] = puntajes.TryGetValue(intencion, out var actual)
                    ? actual + puntos
                    : puntos;
            }

            var mencionaLote = Regex.IsMatch(n, @"\blotes?\b");
            if ((Regex.IsMatch(n, @"\bgast(?:o|os|e|aste)\b") && mencionaLote)
                || n.Contains("gasto por lote")
                || n.Contains("gastos por lote")
                || n.Contains("gasto del lote")
                || n.Contains("gastos del lote")
                || n.Contains("costo del lote")
                || n.Contains("costos del lote"))
            {
                Sumar(IntencionAsistente.GastoPorLote, 3);
            }

            if ((n.Contains("resumen") && Regex.IsMatch(n, @"\bcampan(?:a|ia)\b"))
                || n.Contains("como viene la campana")
                || n.Contains("como va la campana"))
            {
                Sumar(IntencionAsistente.ResumenCampania, 3);
            }

            if (n.Contains("que falta cargar")
                || n.Contains("que me falta")
                || n.Contains("falta cargar")
                || n.Contains("sin labores")
                || n.Contains("sin cargar")
                || n.Contains("pendiente de cargar")
                || (n.Contains("que falta") && !n.Contains("stock")))
            {
                Sumar(IntencionAsistente.QueFaltaCargar, 3);
            }

            if (Regex.IsMatch(n, @"\bstock\b") || n.Contains("inventario") || n.Contains("reponer"))
            {
                Sumar(IntencionAsistente.StockBajo, 3);
            }

            if (Regex.IsMatch(n, @"\bventas?\b")
                || Regex.IsMatch(n, @"\bvendi\b")
                || Regex.IsMatch(n, @"\bingresos?\b")
                || n.Contains("margen")
                || n.Contains("rentabilidad")
                || Regex.IsMatch(n, @"\bfacture\b"))
            {
                Sumar(IntencionAsistente.VentasMargen, 3);
            }

            if (puntajes.Count == 0)
                return IntencionAsistente.Desconocida;

            var maximo = puntajes.Values.Max();
            var ganadoras = puntajes.Where(p => p.Value == maximo).Select(p => p.Key).ToList();
            return ganadoras.Count == 1 ? ganadoras[0] : IntencionAsistente.Ambigua;
        }

        public async Task<OperationResult<RespuestaAsistenteDto>> ConsultarAsync(
            ConsultaAsistenteRequest request,
            CancellationToken cancellationToken = default)
        {
            try
            {
                if (!Habilitado)
                    return OperationResult<RespuestaAsistenteDto>.Failure(
                        "El asistente de IA no está habilitado.", "ASISTENTE_DESHABILITADO");

                var idLicencia = _userContext.IdLicencia;
                if (!idLicencia.HasValue)
                    return OperationResult<RespuestaAsistenteDto>.Failure(
                        "No hay una licencia activa para operar.", "NO_LICENSE");

                var pregunta = (request?.Pregunta ?? string.Empty).Trim();
                if (pregunta.Length == 0)
                    return OperationResult<RespuestaAsistenteDto>.Failure(
                        "Escribí una consulta para el asistente.", "VALIDATION_ERROR");
                if (pregunta.Length > MaxPregunta)
                    return OperationResult<RespuestaAsistenteDto>.Failure(
                        $"La consulta no puede superar los {MaxPregunta} caracteres.", "VALIDATION_ERROR");

                var licencia = await _unitOfWork.Repository<Licencia>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(l => l.Id == idLicencia.Value, cancellationToken);

                var periodo = TimeHelper.GetArgentinaTime().ToString("yyyyMM", CultureInfo.InvariantCulture);
                var cupo = await PlanCapacidades.CupoIAMesAsync(_unitOfWork, licencia);
                var disponible = await Fase2ConsumoIA.ValidarDisponibleAsync(
                    _unitOfWork, licencia, periodo, cancellationToken,
                    configuration: _configuration, tenantAccessor: _tenantAccessor);
                if (!disponible.Success)
                    return OperationResult<RespuestaAsistenteDto>.Failure(disponible.ErrorMessage, disponible.ErrorCode);

                var (intencion, loteRemoto, usoRemoto, llamadaRemota) = await ClasificarIntencionAsync(pregunta, cancellationToken);

                // Si hubo una llamada paga al proveedor remoto, se registra el
                // consumo INMEDIATAMENTE, antes de cualquier retorno temprano
                // (intención desconocida/ambigua, sin campaña o campaña inválida).
                var cantidadServicio = 0;
                var consumoRegistrado = false;
                if (llamadaRemota)
                {
                    cantidadServicio = await Fase2ConsumoIA.RegistrarAsync(
                        _unitOfWork, Fase2ConsumoIA.ServicioIA, periodo, cancellationToken,
                        tokensEntrada: usoRemoto?.TokensEntrada ?? 0,
                        tokensSalida: usoRemoto?.TokensSalida ?? 0,
                        costoEstimadoUsd: usoRemoto?.CostoEstimadoUsd ?? 0m,
                        logger: _logger,
                        configuration: _configuration,
                        tenantAccessor: _tenantAccessor,
                        idLicencia: idLicencia);
                    consumoRegistrado = true;
                }

                RespuestaAsistenteDto CompletarCupo(RespuestaAsistenteDto respuestaParcial)
                {
                    if (consumoRegistrado)
                    {
                        respuestaParcial.CupoUsado = cantidadServicio;
                        respuestaParcial.CupoLimite = cupo;
                    }
                    return respuestaParcial;
                }

                if (intencion == IntencionAsistente.Desconocida)
                {
                    var mensaje = EsIntentoInyeccion(pregunta)
                        ? "Solo puedo responder consultas de lectura sobre tus datos (gastos, campaña, stock, ventas y lotes). No ejecuto acciones ni modifico información."
                        : "No pude interpretar la consulta. Probá con alguna de las sugerencias o abrí la pantalla correspondiente.";
                    return OperationResult<RespuestaAsistenteDto>.SuccessResult(CompletarCupo(new RespuestaAsistenteDto
                    {
                        Intencion = IntencionAsistente.Desconocida.ToString(),
                        Respuesta = mensaje,
                        Enlaces = new List<EnlaceAsistenteDto>
                        {
                            new() { Titulo = "Gastos", Url = "/Gasto/Index" },
                            new() { Titulo = "Reportes", Url = "/Reporte/ComparativaCampos" }
                        },
                        Sugerencias = SugerenciasBase.ToList()
                    }));
                }

                if (intencion == IntencionAsistente.Ambigua)
                {
                    return OperationResult<RespuestaAsistenteDto>.SuccessResult(CompletarCupo(new RespuestaAsistenteDto
                    {
                        Intencion = IntencionAsistente.Ambigua.ToString(),
                        Respuesta = "La consulta puede referirse a más de un tema. Precisala con una sola pregunta (gasto por lote, resumen de campaña, qué falta cargar, stock bajo o ventas y margen).",
                        Enlaces = new List<EnlaceAsistenteDto>
                        {
                            new() { Titulo = "Gastos", Url = "/Gasto/Index" },
                            new() { Titulo = "Reportes", Url = "/Reporte/ComparativaCampos" }
                        },
                        Sugerencias = SugerenciasBase.ToList()
                    }));
                }

                if (!_userContext.IdCampaña.HasValue)
                {
                    return OperationResult<RespuestaAsistenteDto>.SuccessResult(CompletarCupo(new RespuestaAsistenteDto
                    {
                        Intencion = intencion.ToString(),
                        Respuesta = "No hay una campaña activa seleccionada. Elegí una campaña para consultar sus datos.",
                        Enlaces = new List<EnlaceAsistenteDto>
                        {
                            new() { Titulo = "Campañas", Url = "/Campania/Index" }
                        },
                        Sugerencias = SugerenciasBase.ToList()
                    }));
                }

                var idCampania = _userContext.IdCampaña.Value;
                var campania = await _unitOfWork.Repository<Campania>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(c => c.Id == idCampania, cancellationToken);
                if (campania == null)
                {
                    return OperationResult<RespuestaAsistenteDto>.SuccessResult(CompletarCupo(new RespuestaAsistenteDto
                    {
                        Intencion = intencion.ToString(),
                        Respuesta = "No se encontró la campaña activa en tu licencia. Seleccioná una campaña válida.",
                        Enlaces = new List<EnlaceAsistenteDto>
                        {
                            new() { Titulo = "Campañas", Url = "/Campania/Index" }
                        },
                        Sugerencias = SugerenciasBase.ToList()
                    }));
                }

                RespuestaAsistenteDto respuesta = intencion switch
                {
                    IntencionAsistente.GastoPorLote => await ResponderGastoPorLoteAsync(
                        idCampania, campania, ExtraerReferenciaLote(pregunta) ?? ExtraerReferenciaRemota(loteRemoto), cancellationToken),
                    IntencionAsistente.ResumenCampania => await ResponderResumenCampaniaAsync(idCampania, campania, cancellationToken),
                    IntencionAsistente.QueFaltaCargar => await ResponderQueFaltaCargarAsync(idCampania, campania, cancellationToken),
                    IntencionAsistente.StockBajo => await ResponderStockBajoAsync(campania, cancellationToken),
                    _ => await ResponderVentasMargenAsync(idCampania, campania, cancellationToken)
                };

                if (!consumoRegistrado)
                {
                    cantidadServicio = await Fase2ConsumoIA.RegistrarAsync(
                        _unitOfWork, Fase2ConsumoIA.ServicioIA, periodo, cancellationToken,
                        tokensEntrada: usoRemoto?.TokensEntrada ?? 0,
                        tokensSalida: usoRemoto?.TokensSalida ?? 0,
                        costoEstimadoUsd: usoRemoto?.CostoEstimadoUsd ?? 0m,
                        logger: _logger,
                        configuration: _configuration,
                        tenantAccessor: _tenantAccessor,
                        idLicencia: idLicencia);
                }
                respuesta.CupoUsado = cantidadServicio;
                respuesta.CupoLimite = cupo;

                // Auditoría mínima: nunca se persiste ni loguea el texto libre de la pregunta.
                _logger.LogInformation(
                    "Asistente IA: licencia {IdLicencia}, campaña {IdCampania}, intención {Intencion}",
                    idLicencia.Value, idCampania, respuesta.Intencion);

                return OperationResult<RespuestaAsistenteDto>.SuccessResult(respuesta);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al procesar consulta del asistente IA");
                return OperationResult<RespuestaAsistenteDto>.Failure(
                    "No se pudo procesar la consulta.", "DATABASE_ERROR");
            }
        }

        private async Task<(IntencionAsistente Intencion, string? LoteReferencia, UsoIAServicio? Uso, bool LlamadaRemota)> ClasificarIntencionAsync(
            string pregunta,
            CancellationToken cancellationToken)
        {
            var local = DetectarIntencion(pregunta);
            if (!_iaProvider.ProveedorRemotoConfigurado)
                return (local, null, null, false);

            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(TimeSpan.FromSeconds(TimeoutSeconds));

                ClasificacionAsistenteDto? clasificacion;
                UsoIAServicio? uso = null;
                if (_iaProvider is IDocumentoIAProviderConUso conUso)
                {
                    var remotaConUso = await conUso.ClasificarIntencionConUsoAsync(pregunta, cts.Token);
                    if (!remotaConUso.Success || remotaConUso.Data == null)
                        return (local, null, null, false);
                    uso = remotaConUso.Data.Uso;
                    if (!remotaConUso.Data.Exito)
                        return (local, null, uso, true);
                    clasificacion = remotaConUso.Data.Clasificacion;
                }
                else
                {
                    var remota = await _iaProvider.ClasificarIntencionAsync(pregunta, cts.Token);
                    if (!remota.Success || remota.Data == null)
                        return (local, null, null, false);
                    clasificacion = remota.Data;
                }

                if (!TryParseIntencionWhitelist(clasificacion.Intencion, out var intencion))
                    return (IntencionAsistente.Desconocida, null, uso, true);

                return (intencion, clasificacion.LoteReferencia, uso, true);
            }
            catch (OperationCanceledException)
            {
                return (local, null, null, false);
            }
        }

        private static bool TryParseIntencionWhitelist(string? valor, out IntencionAsistente intencion)
        {
            intencion = IntencionAsistente.Desconocida;
            if (string.IsNullOrWhiteSpace(valor))
                return false;

            if (!Enum.TryParse<IntencionAsistente>(valor.Trim(), ignoreCase: true, out var parseada))
                return false;

            if (!Whitelist.Contains(parseada))
                return false;

            intencion = parseada;
            return true;
        }

        private sealed class ReferenciaLote
        {
            public bool EsNumero { get; init; }
            public int Numero { get; init; }
            public string? Nombre { get; init; }
        }

        private static ReferenciaLote? ExtraerReferenciaLote(string? pregunta)
        {
            var n = NormalizarTexto(pregunta);
            var numero = Regex.Match(n, @"\blote\s+(?:n[ro°º.]*\.?\s*)?#?\s*(\d+)\b");
            if (numero.Success && int.TryParse(numero.Groups[1].Value, out var id))
                return new ReferenciaLote { EsNumero = true, Numero = id };

            var almohadilla = Regex.Match(n, @"#\s*(\d+)\b");
            if (almohadilla.Success && int.TryParse(almohadilla.Groups[1].Value, out var idAlmohadilla))
                return new ReferenciaLote { EsNumero = true, Numero = idAlmohadilla };

            var nombre = Regex.Match(n, @"\blote\s+([a-z0-9][^?.,;]*)");
            if (nombre.Success)
            {
                var fragmento = nombre.Groups[1].Value.Trim();
                fragmento = Regex.Replace(
                    fragmento,
                    @"\s+(?:en|para|de)\s+(?:la\s+|el\s+|esta\s+|este\s+)?(?:campana|campania).*$",
                    string.Empty).Trim();
                fragmento = Regex.Replace(fragmento, @"\s+(?:en|para)$", string.Empty).Trim();
                if (fragmento.Length > 0)
                    return new ReferenciaLote { Nombre = fragmento };
            }

            return null;
        }

        private static ReferenciaLote? ExtraerReferenciaRemota(string? loteReferencia)
        {
            if (string.IsNullOrWhiteSpace(loteReferencia))
                return null;

            var n = NormalizarTexto(loteReferencia);
            if (int.TryParse(n, NumberStyles.Integer, CultureInfo.InvariantCulture, out var numero))
                return new ReferenciaLote { EsNumero = true, Numero = numero };

            var sinPrefijo = Regex.Replace(n, @"^lote\s+", string.Empty).Trim();
            if (int.TryParse(sinPrefijo, NumberStyles.Integer, CultureInfo.InvariantCulture, out var numero2))
                return new ReferenciaLote { EsNumero = true, Numero = numero2 };

            return sinPrefijo.Length > 0 ? new ReferenciaLote { Nombre = sinPrefijo } : null;
        }

        private async Task<RespuestaAsistenteDto> ResponderGastoPorLoteAsync(
            int idCampania,
            Campania campania,
            ReferenciaLote? referencia,
            CancellationToken cancellationToken)
        {
            if (referencia == null)
            {
                return new RespuestaAsistenteDto
                {
                    Intencion = IntencionAsistente.GastoPorLote.ToString(),
                    Respuesta = $"¿De qué lote querés consultar el gasto? Por ejemplo: «¿cuánto gasté en el lote 3?». Campaña activa: «{campania.Nombre}».",
                    Enlaces = new List<EnlaceAsistenteDto>
                    {
                        new() { Titulo = "Lotes", Url = "/Lote/Index" },
                        new() { Titulo = "Gastos", Url = "/Gasto/Index" }
                    }
                };
            }

            var lotes = await _unitOfWork.Repository<Lote>().Query()
                .AsNoTracking()
                .Where(l => l.IdCampania == idCampania)
                .ToListAsync(cancellationToken);

            var coincidencias = BuscarLotes(lotes, referencia);
            if (coincidencias.Count > 1)
            {
                var nombres = string.Join(", ", coincidencias.Take(8).Select(l => l.Nombre));
                return new RespuestaAsistenteDto
                {
                    Intencion = IntencionAsistente.Ambigua.ToString(),
                    Respuesta = $"Encontré varios lotes que coinciden: {nombres}. Indicá el nombre o ID exacto.",
                    Enlaces = new List<EnlaceAsistenteDto>
                    {
                        new() { Titulo = "Lotes", Url = "/Lote/Index" }
                    }
                };
            }

            if (coincidencias.Count == 0)
            {
                return new RespuestaAsistenteDto
                {
                    Intencion = IntencionAsistente.GastoPorLote.ToString(),
                    Respuesta = $"No encontré ese lote en la campaña «{campania.Nombre}». Revisá el nombre o ID en la pantalla de lotes.",
                    Enlaces = new List<EnlaceAsistenteDto>
                    {
                        new() { Titulo = "Lotes", Url = "/Lote/Index" },
                        new() { Titulo = "Gastos", Url = "/Gasto/Index" }
                    }
                };
            }

            var lote = coincidencias[0];
            var labores = await SumarCostosLaboresAsync(idCampania, lote.Id, cancellationToken);
            var gastos = await SumarGastosAsync(idCampania, cancellationToken);

            return new RespuestaAsistenteDto
            {
                Intencion = IntencionAsistente.GastoPorLote.ToString(),
                Respuesta = $"En la campaña «{campania.Nombre}», el lote «{lote.Nombre}» tiene {labores.Cantidad} labor(es) " +
                            $"por {FormatearARS(labores.ARS)} ({FormatearUSD(labores.USD)}). " +
                            $"Los gastos generales de la campaña suman {FormatearARS(gastos.ARS)} ({FormatearUSD(gastos.USD)}).",
                Enlaces = new List<EnlaceAsistenteDto>
                {
                    new() { Titulo = "Gastos", Url = "/Gasto/Index" },
                    new() { Titulo = "Comparativa de campos", Url = "/Reporte/ComparativaCampos" },
                    new() { Titulo = "Labores", Url = "/Actividad/Index" }
                }
            };
        }

        private static List<Lote> BuscarLotes(List<Lote> lotes, ReferenciaLote referencia)
        {
            if (referencia.EsNumero)
            {
                var numero = referencia.Numero;
                var texto = numero.ToString(CultureInfo.InvariantCulture);
                var porNombre = lotes.Where(l =>
                {
                    var nombre = NormalizarTexto(l.Nombre);
                    return nombre == $"lote {texto}"
                        || nombre == texto
                        || nombre.EndsWith($" {texto}", StringComparison.Ordinal)
                        || Regex.IsMatch(nombre, $@"\blote\s+{texto}\b");
                }).ToList();

                if (porNombre.Count > 0)
                    return porNombre;

                var porId = lotes.Where(l => l.Id == numero).ToList();
                return porId;
            }

            var fragmento = referencia.Nombre ?? string.Empty;
            return lotes.Where(l => NormalizarTexto(l.Nombre).Contains(fragmento, StringComparison.Ordinal)).ToList();
        }

        private async Task<RespuestaAsistenteDto> ResponderResumenCampaniaAsync(
            int idCampania,
            Campania campania,
            CancellationToken cancellationToken)
        {
            var labores = await SumarCostosLaboresAsync(idCampania, null, cancellationToken);
            var gastos = await SumarGastosAsync(idCampania, cancellationToken);
            var ventas = await SumarVentasAsync(idCampania, cancellationToken);
            var costoTotal = labores.ARS + gastos.ARS;
            var margen = ventas.ARS - costoTotal;

            return new RespuestaAsistenteDto
            {
                Intencion = IntencionAsistente.ResumenCampania.ToString(),
                Respuesta = $"Resumen de la campaña «{campania.Nombre}»: {labores.Cantidad} labor(es) por " +
                            $"{FormatearARS(labores.ARS)}, gastos generales por {FormatearARS(gastos.ARS)}, " +
                            $"ventas por {FormatearARS(ventas.ARS)} ({ventas.Cantidad} registro(s)) y " +
                            $"margen estimado {FormatearARS(margen)}.",
                Enlaces = new List<EnlaceAsistenteDto>
                {
                    new() { Titulo = "Reportes", Url = "/Reporte/ComparativaCampos" },
                    new() { Titulo = "Gastos", Url = "/Gasto/Index" },
                    new() { Titulo = "Ventas de grano", Url = "/VentaGrano/Index" }
                }
            };
        }

        private async Task<RespuestaAsistenteDto> ResponderQueFaltaCargarAsync(
            int idCampania,
            Campania campania,
            CancellationToken cancellationToken)
        {
            var lotes = await _unitOfWork.Repository<Lote>().Query()
                .AsNoTracking()
                .Where(l => l.IdCampania == idCampania)
                .ToListAsync(cancellationToken);
            var conLabores = await ObtenerLotesConLaboresAsync(idCampania, cancellationToken);
            var sinLabores = lotes.Where(l => !conLabores.Contains(l.Id)).OrderBy(l => l.Nombre).ToList();

            var campos = await _unitOfWork.Repository<Campo>().Query()
                .AsNoTracking()
                .ToListAsync(cancellationToken);
            var camposSinLotes = campos
                .Where(c => !lotes.Any(l => l.IdCampo == c.Id))
                .OrderBy(c => c.Nombre)
                .Select(c => c.Nombre)
                .ToList();

            string texto;
            if (sinLabores.Count == 0)
            {
                texto = $"Todos los lotes de la campaña «{campania.Nombre}» tienen al menos una labor registrada.";
            }
            else
            {
                var nombres = string.Join(", ", sinLabores.Take(20).Select(l => l.Nombre));
                var extra = sinLabores.Count > 20 ? $" y {sinLabores.Count - 20} más" : string.Empty;
                texto = $"En la campaña «{campania.Nombre}» hay {sinLabores.Count} lote(s) sin labores cargadas: {nombres}{extra}.";
            }

            if (camposSinLotes.Count > 0)
            {
                var nombresCampos = string.Join(", ", camposSinLotes.Take(10));
                var extraCampos = camposSinLotes.Count > 10 ? $" y {camposSinLotes.Count - 10} más" : string.Empty;
                texto += $" Campos sin lotes en la campaña: {nombresCampos}{extraCampos}.";
            }

            return new RespuestaAsistenteDto
            {
                Intencion = IntencionAsistente.QueFaltaCargar.ToString(),
                Respuesta = texto,
                Enlaces = new List<EnlaceAsistenteDto>
                {
                    new() { Titulo = "Labores", Url = "/Actividad/Index" },
                    new() { Titulo = "Lotes", Url = "/Lote/Index" },
                    new() { Titulo = "Campos", Url = "/Campo/Index" }
                }
            };
        }

        private async Task<RespuestaAsistenteDto> ResponderStockBajoAsync(
            Campania campania,
            CancellationToken cancellationToken)
        {
            var productos = await _unitOfWork.Repository<Producto>().Query()
                .AsNoTracking()
                .Where(p => p.Activo && p.StockMinimo != null)
                .ToListAsync(cancellationToken);
            var stocks = await _unitOfWork.Repository<StockProductoDeposito>().Query()
                .AsNoTracking()
                .Select(s => new { s.IdProducto, s.Cantidad })
                .ToListAsync(cancellationToken);
            var stockPorProducto = stocks
                .GroupBy(s => s.IdProducto)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Cantidad));

            var bajos = productos
                .Select(p => new
                {
                    Producto = p,
                    Actual = stockPorProducto.TryGetValue(p.Id, out var cantidad) ? cantidad : 0m
                })
                .Where(x => x.Actual < x.Producto.StockMinimo!.Value)
                .OrderBy(x => x.Producto.Nombre)
                .ToList();

            string texto;
            if (bajos.Count == 0)
            {
                texto = $"No hay productos por debajo del stock mínimo en la campaña «{campania.Nombre}».";
            }
            else
            {
                var detalle = string.Join("; ", bajos.Take(15).Select(x =>
                    $"{x.Producto.Nombre}: {FormatearNumero(x.Actual)} (mínimo {FormatearNumero(x.Producto.StockMinimo!.Value)})"));
                var extra = bajos.Count > 15 ? $" y {bajos.Count - 15} producto(s) más" : string.Empty;
                texto = $"Hay {bajos.Count} producto(s) con stock bajo: {detalle}{extra}.";
            }

            return new RespuestaAsistenteDto
            {
                Intencion = IntencionAsistente.StockBajo.ToString(),
                Respuesta = texto,
                Enlaces = new List<EnlaceAsistenteDto>
                {
                    new() { Titulo = "Stock y movimientos", Url = "/MovimientoStock/Index" },
                    new() { Titulo = "Productos", Url = "/Producto/Index" }
                }
            };
        }

        private async Task<RespuestaAsistenteDto> ResponderVentasMargenAsync(
            int idCampania,
            Campania campania,
            CancellationToken cancellationToken)
        {
            var labores = await SumarCostosLaboresAsync(idCampania, null, cancellationToken);
            var gastos = await SumarGastosAsync(idCampania, cancellationToken);
            var ventas = await SumarVentasAsync(idCampania, cancellationToken);
            var costoTotal = labores.ARS + gastos.ARS;
            var margen = ventas.ARS - costoTotal;

            var text = ventas.Cantidad == 0
                ? $"No hay ventas registradas en la campaña «{campania.Nombre}». Los costos cargados suman {FormatearARS(costoTotal)} ({FormatearUSD(labores.USD + gastos.USD)})."
                : $"En la campaña «{campania.Nombre}» hay {ventas.Cantidad} venta(s) por {FormatearARS(ventas.ARS)} ({FormatearUSD(ventas.USD)}). " +
                  $"Costos: {FormatearARS(costoTotal)}. Margen estimado: {FormatearARS(margen)}.";

            return new RespuestaAsistenteDto
            {
                Intencion = IntencionAsistente.VentasMargen.ToString(),
                Respuesta = text,
                Enlaces = new List<EnlaceAsistenteDto>
                {
                    new() { Titulo = "Ventas de grano", Url = "/VentaGrano/Index" },
                    new() { Titulo = "Comparativa de campos", Url = "/Reporte/ComparativaCampos" }
                }
            };
        }

        private sealed class Totales
        {
            public decimal ARS { get; set; }
            public decimal USD { get; set; }
            public int Cantidad { get; set; }
        }

        private async Task<Totales> SumarCostosLaboresAsync(
            int idCampania,
            int? idLote,
            CancellationToken cancellationToken)
        {
            var total = new Totales();
            await AcumularAsync<Siembra>(idCampania, idLote, total, cancellationToken);
            await AcumularAsync<Riego>(idCampania, idLote, total, cancellationToken);
            await AcumularAsync<Fertilizacion>(idCampania, idLote, total, cancellationToken);
            await AcumularAsync<Pulverizacion>(idCampania, idLote, total, cancellationToken);
            await AcumularAsync<Monitoreo>(idCampania, idLote, total, cancellationToken);
            await AcumularAsync<AnalisisSuelo>(idCampania, idLote, total, cancellationToken);
            await AcumularAsync<Cosecha>(idCampania, idLote, total, cancellationToken);
            await AcumularAsync<OtraLabor>(idCampania, idLote, total, cancellationToken);
            await AcumularAsync<Acopio>(idCampania, idLote, total, cancellationToken);
            return total;
        }

        private async Task AcumularAsync<T>(
            int idCampania,
            int? idLote,
            Totales total,
            CancellationToken cancellationToken) where T : EntityBase, ILabor
        {
            var query = _unitOfWork.Repository<T>().Query()
                .AsNoTracking()
                .Where(x => EF.Property<int>(x, "IdCampania") == idCampania);
            if (idLote.HasValue)
                query = query.Where(x => EF.Property<int>(x, "IdLote") == idLote.Value);

            var registros = await query
                .Select(x => new
                {
                    ARS = EF.Property<decimal?>(x, "CostoARS"),
                    USD = EF.Property<decimal?>(x, "CostoUSD")
                })
                .ToListAsync(cancellationToken);

            total.ARS += registros.Sum(r => r.ARS ?? 0m);
            total.USD += registros.Sum(r => r.USD ?? 0m);
            total.Cantidad += registros.Count;
        }

        private async Task<HashSet<int>> ObtenerLotesConLaboresAsync(int idCampania, CancellationToken cancellationToken)
        {
            var ids = new HashSet<int>();

            async Task AgregarAsync<T>() where T : class, ILabor
            {
                var lotes = await _unitOfWork.Repository<T>().Query()
                    .AsNoTracking()
                    .Where(x => EF.Property<int>(x, "IdCampania") == idCampania)
                    .Select(x => EF.Property<int>(x, "IdLote"))
                    .Distinct()
                    .ToListAsync(cancellationToken);
                ids.UnionWith(lotes);
            }

            await AgregarAsync<Siembra>();
            await AgregarAsync<Riego>();
            await AgregarAsync<Fertilizacion>();
            await AgregarAsync<Pulverizacion>();
            await AgregarAsync<Monitoreo>();
            await AgregarAsync<AnalisisSuelo>();
            await AgregarAsync<Cosecha>();
            await AgregarAsync<OtraLabor>();
            await AgregarAsync<Acopio>();
            return ids;
        }

        private async Task<Totales> SumarGastosAsync(int idCampania, CancellationToken cancellationToken)
        {
            var registros = await _unitOfWork.Repository<Gasto>().Query()
                .AsNoTracking()
                .Where(g => g.IdCampania == idCampania)
                .Select(g => new { g.CostoARS, g.CostoUSD })
                .ToListAsync(cancellationToken);

            return new Totales
            {
                ARS = registros.Sum(r => r.CostoARS ?? 0m),
                USD = registros.Sum(r => r.CostoUSD ?? 0m),
                Cantidad = registros.Count
            };
        }

        private async Task<Totales> SumarVentasAsync(int idCampania, CancellationToken cancellationToken)
        {
            var registros = await _unitOfWork.Repository<VentaGrano>().Query()
                .AsNoTracking()
                .Where(v => v.IdCampania == idCampania && !v.Anulada)
                .Select(v => new { v.TotalARS, v.TotalUSD })
                .ToListAsync(cancellationToken);

            return new Totales
            {
                ARS = registros.Sum(r => r.TotalARS),
                USD = registros.Sum(r => r.TotalUSD),
                Cantidad = registros.Count
            };
        }

        private static string FormatearNumero(decimal valor)
            => valor.ToString("N2", CultureInfo.GetCultureInfo("es-AR"));

        private static string FormatearARS(decimal valor) => "$ " + FormatearNumero(valor);

        private static string FormatearUSD(decimal valor) => "US$ " + FormatearNumero(valor);

        private static int LeerEnteroPositivo(string? valor, int porDefecto)
        {
            return int.TryParse(valor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var numero) && numero > 0
                ? numero
                : porDefecto;
        }
    }

    /// <summary>
    /// Control de cupo y registro de consumo mensual para los servicios de IA
    /// (asistente y lectura de documentos). Usa el repositorio ConsumoServicio
    /// con los query filters de tenancy; el write guard completa IdLicencia.
    /// </summary>
    internal static class Fase2ConsumoIA
    {
        public const string ServicioIA = "IA";
        public const string ServicioDocumentoIA = "DocumentoIA";
        private static readonly ConcurrentDictionary<string, SemaphoreSlim> _registroLocks = new();

        public static async Task<OperationResult> ValidarDisponibleAsync(
            IUnitOfWork unitOfWork,
            Licencia? licencia,
            string periodo,
            CancellationToken cancellationToken = default,
            IConfiguration? configuration = null,
            ITenantScopeAccessor? tenantAccessor = null)
        {
            if (licencia == null || !await PlanCapacidades.PermiteIAAsync(unitOfWork, licencia))
                return OperationResult.Failure("Tu plan actual no incluye funciones de IA.", "PLAN_LIMIT");

            var cupo = await PlanCapacidades.CupoIAMesAsync(unitOfWork, licencia);
            if (cupo.HasValue)
            {
                if (cupo.Value <= 0)
                    return OperationResult.Failure("Tu plan no tiene cupo de IA disponible.", "PLAN_LIMIT");

                var consumos = await unitOfWork.Repository<ConsumoServicio>().Query()
                    .AsNoTracking()
                    .Where(c => c.Periodo == periodo
                        && (c.Servicio == ServicioIA || c.Servicio == ServicioDocumentoIA))
                    .Select(c => c.Cantidad)
                    .ToListAsync(cancellationToken);
                if (consumos.Sum() >= cupo.Value)
                    return OperationResult.Failure(
                        "Alcanzaste el cupo mensual de IA de tu plan.", "PLAN_LIMIT");
            }

            var presupuesto = await PresupuestoIAHelper.ValidarDisponibleAsync(
                unitOfWork, configuration, tenantAccessor, periodo, licencia.Id, cancellationToken);
            if (!presupuesto.Success)
                return OperationResult.Failure(presupuesto.ErrorMessage, presupuesto.ErrorCode);

            return OperationResult.SuccessResult();
        }

        public static async Task<int> RegistrarAsync(
            IUnitOfWork unitOfWork,
            string servicio,
            string periodo,
            CancellationToken cancellationToken = default,
            long tokensEntrada = 0,
            long tokensSalida = 0,
            decimal costoEstimadoUsd = 0,
            ILogger? logger = null,
            IConfiguration? configuration = null,
            ITenantScopeAccessor? tenantAccessor = null,
            int? idLicencia = null)
        {
            var entrada = Math.Max(0, tokensEntrada);
            var salida = Math.Max(0, tokensSalida);
            var costo = costoEstimadoUsd > 0m ? costoEstimadoUsd : 0m;

            var gate = _registroLocks.GetOrAdd($"{servicio}:{periodo}", _ => new SemaphoreSlim(1, 1));
            OperationResult<ConsumoServicio>? resultado = null;
            await gate.WaitAsync(cancellationToken);
            try
            {
                for (var intento = 0; intento < 2; intento++)
                {
                    try
                    {
                        resultado = await EfTransactionHelper.ExecuteAsync<ConsumoServicio>(
                            unitOfWork.Context,
                            async () =>
                            {
                                var repositorio = unitOfWork.Repository<ConsumoServicio>();
                                ConsumoServicio? registro;
                                if (unitOfWork.Context.Database.IsRelational())
                                {
                                    registro = await unitOfWork.Context.Set<ConsumoServicio>()
                                        .FromSqlInterpolated(
                                            $"SELECT * FROM dbo.ConsumosServicio WITH (UPDLOCK, HOLDLOCK) WHERE Servicio = {servicio} AND Periodo = {periodo}")
                                        .FirstOrDefaultAsync(cancellationToken);
                                }
                                else
                                {
                                    registro = await repositorio.Query()
                                        .FirstOrDefaultAsync(c => c.Servicio == servicio && c.Periodo == periodo, cancellationToken);
                                }

                                if (registro == null)
                                {
                                    registro = new ConsumoServicio
                                    {
                                        Servicio = servicio,
                                        Periodo = periodo,
                                        Cantidad = 1,
                                        TokensEntrada = entrada,
                                        TokensSalida = salida,
                                        CostoEstimadoUsd = costo
                                    };
                                    await repositorio.AddAsync(registro);
                                }
                                else
                                {
                                    registro.Cantidad += 1;
                                    registro.TokensEntrada += entrada;
                                    registro.TokensSalida += salida;
                                    registro.CostoEstimadoUsd += costo;
                                }

                                var guardados = await unitOfWork.SaveAsync();
                                return guardados > 0 && registro.Id > 0
                                    ? OperationResult<ConsumoServicio>.SuccessResult(registro)
                                    : OperationResult<ConsumoServicio>.Failure("No se pudo registrar el consumo.", "SAVE_FAILED");
                            },
                            cancellationToken);
                        break;
                    }
                    catch (DbUpdateException ex) when (intento == 0 && EsColisionConsumo(ex))
                    {
                        unitOfWork.Context.ChangeTracker.Clear();
                    }
                }

                if (resultado == null || !resultado.Success || resultado.Data == null)
                    throw new InvalidOperationException(
                        resultado?.ErrorMessage ?? "No se pudo registrar el consumo de IA.");
            }
            finally
            {
                gate.Release();
            }

            await AlertasConsumoIA.EvaluarAsync(
                logger,
                unitOfWork,
                idLicencia,
                servicio,
                periodo,
                configuration,
                tenantAccessor,
                cancellationToken);

            return resultado.Data!.Cantidad;
        }

        private static bool EsColisionConsumo(DbUpdateException ex)
        {
            var mensaje = ex.InnerException?.Message ?? ex.Message;
            return mensaje.Contains("UX_ConsumosServicio", StringComparison.OrdinalIgnoreCase)
                || mensaje.Contains("duplicate key", StringComparison.OrdinalIgnoreCase)
                || mensaje.Contains("UNIQUE constraint", StringComparison.OrdinalIgnoreCase);
        }
    }
}
