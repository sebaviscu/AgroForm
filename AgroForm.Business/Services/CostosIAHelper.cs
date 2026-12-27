using System.Globalization;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.IA;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Uso real informado por un proveedor de IA (tokens y/o segundos de audio).
    /// </summary>
    internal sealed class UsoIA
    {
        public long TokensEntrada { get; set; }
        public long TokensSalida { get; set; }
        public decimal SegundosAudio { get; set; }

        public bool TieneDatos => TokensEntrada > 0 || TokensSalida > 0 || SegundosAudio > 0m;
    }

    /// <summary>
    /// Parseo tolerante de la sección usage de respuestas de proveedores IA y
    /// cálculo de costo estimado con los precios configurados. Nunca lanza por
    /// usage ausente, inválido o con tipos inesperados.
    /// </summary>
    internal static class IACostosHelper
    {
        public static UsoIA ParsearUso(JsonElement root)
        {
            var uso = new UsoIA();
            try
            {
                if (root.ValueKind != JsonValueKind.Object)
                    return uso;

                if (!TryGetProperty(root, "usage", out var usage)
                    || usage.ValueKind != JsonValueKind.Object)
                {
                    return uso;
                }

                uso.TokensEntrada = LeerEntero(usage, "prompt_tokens", "input_tokens", "promptTokens", "inputTokens");
                uso.TokensSalida = LeerEntero(usage, "completion_tokens", "output_tokens", "completionTokens", "outputTokens");
                uso.SegundosAudio = LeerDecimal(usage, "seconds", "duration", "audio_seconds", "audioSeconds");
                if (uso.SegundosAudio <= 0m)
                    uso.SegundosAudio = LeerDecimal(root, "duration", "seconds");
            }
            catch
            {
                return new UsoIA();
            }

            return uso;
        }

        public static decimal CalcularCosto(IAPreciosModelo precios, UsoIA? uso)
        {
            if (precios == null || uso == null || !uso.TieneDatos)
                return 0m;
            return precios.CalcularCosto(uso.TokensEntrada, uso.TokensSalida, uso.SegundosAudio);
        }

        private static bool TryGetProperty(JsonElement element, string nombre, out JsonElement valor)
        {
            if (element.TryGetProperty(nombre, out valor))
                return true;

            foreach (var propiedad in element.EnumerateObject())
            {
                if (string.Equals(propiedad.Name, nombre, StringComparison.OrdinalIgnoreCase))
                {
                    valor = propiedad.Value;
                    return true;
                }
            }

            valor = default;
            return false;
        }

        private static long LeerEntero(JsonElement elemento, params string[] propiedades)
        {
            foreach (var propiedad in propiedades)
            {
                if (!TryGetProperty(elemento, propiedad, out var valor))
                    continue;

                var numero = LeerLong(valor);
                if (numero > 0)
                    return numero;
            }
            return 0;
        }

        private static long LeerLong(JsonElement valor)
        {
            try
            {
                if (valor.ValueKind == JsonValueKind.Number)
                {
                    if (valor.TryGetInt64(out var entero))
                        return Math.Max(0, entero);
                    if (valor.TryGetDecimal(out var decimalNumero))
                        return decimalNumero > 0m ? (long)Math.Floor(decimalNumero) : 0;
                    return 0;
                }

                if (valor.ValueKind == JsonValueKind.String)
                {
                    var texto = (valor.GetString() ?? string.Empty).Trim();
                    if (texto.Length == 0)
                        return 0;
                    if (long.TryParse(texto, NumberStyles.Integer, CultureInfo.InvariantCulture, out var entero))
                        return Math.Max(0, entero);
                    if (decimal.TryParse(
                            texto,
                            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint
                                | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite,
                            CultureInfo.InvariantCulture,
                            out var decimalTexto))
                        return decimalTexto > 0m ? (long)Math.Floor(decimalTexto) : 0;
                }
            }
            catch
            {
                return 0;
            }

            return 0;
        }

        private static decimal LeerDecimal(JsonElement elemento, params string[] propiedades)
        {
            foreach (var propiedad in propiedades)
            {
                if (!TryGetProperty(elemento, propiedad, out var valor))
                    continue;

                var numero = LeerDecimalValor(valor);
                if (numero > 0m)
                    return numero;
            }
            return 0m;
        }

        private static decimal LeerDecimalValor(JsonElement valor)
        {
            try
            {
                if (valor.ValueKind == JsonValueKind.Number)
                    return valor.TryGetDecimal(out var numero) && numero > 0m ? numero : 0m;

                if (valor.ValueKind == JsonValueKind.String)
                {
                    var texto = (valor.GetString() ?? string.Empty).Trim();
                    if (texto.Length == 0)
                        return 0m;
                    return decimal.TryParse(
                        texto,
                        NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint
                            | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite,
                        CultureInfo.InvariantCulture,
                        out var numero) && numero > 0m
                            ? numero
                            : 0m;
                }
            }
            catch
            {
                return 0m;
            }

            return 0m;
        }
    }

    /// <summary>
    /// Verificación del presupuesto mensual de IA (global y opcional por
    /// licencia). El agregado global se hace dentro de un system scope acotado
    /// que sólo lee la suma de costos de ConsumoServicio del período, sin
    /// exponer filas ni montos de otras licencias.
    /// </summary>
    internal static class PresupuestoIAHelper
    {
        public const string ErrorCodePresupuestoAgotado = "PRESUPUESTO_AGOTADO";
        public const string ErrorCodePresupuestoNoVerificable = "PRESUPUESTO_NO_VERIFICABLE";
        public const string MensajePresupuestoAgotado =
            "Se alcanzó el presupuesto mensual de IA configurado. Intentá nuevamente el próximo período.";

        public static async Task<OperationResult> ValidarDisponibleAsync(
            IUnitOfWork unitOfWork,
            IConfiguration? configuration,
            ITenantScopeAccessor? tenantAccessor,
            string periodo,
            int? idLicencia = null,
            CancellationToken cancellationToken = default)
        {
            var precios = IAPreciosSettings.From(configuration);
            if (precios.PresupuestoMensualUsdGlobal <= 0m
                && precios.PresupuestoMensualUsdPorLicencia <= 0m)
            {
                return OperationResult.SuccessResult();
            }

            try
            {
                if (precios.PresupuestoMensualUsdPorLicencia > 0m && idLicencia.HasValue)
                {
                    var consumido = await ObtenerCostoLicenciaAsync(
                        unitOfWork, idLicencia.Value, periodo, cancellationToken);
                    if (consumido >= precios.PresupuestoMensualUsdPorLicencia)
                        return OperationResult.Failure(MensajePresupuestoAgotado, ErrorCodePresupuestoAgotado);
                }

                if (precios.PresupuestoMensualUsdGlobal > 0m && tenantAccessor != null)
                {
                    var consumidoGlobal = await ObtenerCostoGlobalAsync(
                        unitOfWork, tenantAccessor, periodo, cancellationToken);
                    if (consumidoGlobal >= precios.PresupuestoMensualUsdGlobal)
                        return OperationResult.Failure(MensajePresupuestoAgotado, ErrorCodePresupuestoAgotado);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                // Fail-closed: si no se puede verificar el presupuesto no se
                // habilita una llamada paga al proveedor.
                return OperationResult.Failure(
                    "No se pudo verificar el presupuesto mensual de IA.",
                    ErrorCodePresupuestoNoVerificable);
            }

            return OperationResult.SuccessResult();
        }

        public static async Task<decimal> ObtenerCostoLicenciaAsync(
            IUnitOfWork unitOfWork,
            int idLicencia,
            string periodo,
            CancellationToken cancellationToken = default)
        {
            var costos = await unitOfWork.Repository<ConsumoServicio>().Query()
                .AsNoTracking()
                .Where(c => c.IdLicencia == idLicencia
                    && c.Periodo == periodo
                    && (c.Servicio == Fase2ConsumoIA.ServicioIA || c.Servicio == Fase2ConsumoIA.ServicioDocumentoIA))
                .Select(c => c.CostoEstimadoUsd)
                .ToListAsync(cancellationToken);
            return costos.Sum();
        }

        public static async Task<decimal> ObtenerCostoGlobalAsync(
            IUnitOfWork unitOfWork,
            ITenantScopeAccessor tenantAccessor,
            string periodo,
            CancellationToken cancellationToken = default)
        {
            using var _ = tenantAccessor.BeginSystemScope("presupuesto global IA (agregado de consumo)");
            var costos = await unitOfWork.Repository<ConsumoServicio>().Query()
                .AsNoTracking()
                .Where(c => c.Periodo == periodo
                    && (c.Servicio == Fase2ConsumoIA.ServicioIA || c.Servicio == Fase2ConsumoIA.ServicioDocumentoIA))
                .Select(c => c.CostoEstimadoUsd)
                .ToListAsync(cancellationToken);
            return costos.Sum();
        }
    }

    internal sealed class AlertaUmbralIA
    {
        public string Recurso { get; init; } = string.Empty;
        public decimal Porcentaje { get; init; }
    }

    /// <summary>
    /// Alertas internas al 80% (Warning) y 100% (Error) del cupo del plan y de
    /// los presupuestos de IA. Nunca lanza ni bloquea el registro de consumo y
    /// no registra secretos ni montos de otras licencias.
    /// </summary>
    internal static class AlertasConsumoIA
    {
        private const decimal UmbralAdvertencia = 0.8m;

        public static async Task EvaluarAsync(
            ILogger? logger,
            IUnitOfWork unitOfWork,
            int? idLicencia,
            string servicio,
            string periodo,
            IConfiguration? configuration,
            ITenantScopeAccessor? tenantAccessor,
            CancellationToken cancellationToken = default)
        {
            if (logger == null || !idLicencia.HasValue)
                return;

            try
            {
                var alertas = new List<AlertaUmbralIA>();

                var licencia = await unitOfWork.Repository<Licencia>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(l => l.Id == idLicencia.Value, cancellationToken);
                if (licencia != null)
                {
                    if (servicio is Fase2ConsumoIA.ServicioIA or Fase2ConsumoIA.ServicioDocumentoIA)
                    {
                        var cupo = await PlanCapacidades.CupoIAMesAsync(unitOfWork, licencia);
                        if (cupo.HasValue && cupo.Value > 0)
                        {
                            var cantidades = await unitOfWork.Repository<ConsumoServicio>().Query()
                                .AsNoTracking()
                                .Where(c => c.IdLicencia == idLicencia.Value
                                    && c.Periodo == periodo
                                    && (c.Servicio == Fase2ConsumoIA.ServicioIA
                                        || c.Servicio == Fase2ConsumoIA.ServicioDocumentoIA))
                                .Select(c => c.Cantidad)
                                .ToListAsync(cancellationToken);
                            var consumido = cantidades.Sum();
                            alertas.Add(new AlertaUmbralIA
                            {
                                Recurso = "cupo mensual de IA",
                                Porcentaje = consumido / (decimal)cupo.Value
                            });
                        }
                    }
                    else if (string.Equals(servicio, "WhatsApp", StringComparison.OrdinalIgnoreCase))
                    {
                        var cupo = await PlanCapacidades.CupoWhatsAppMesAsync(unitOfWork, licencia);
                        if (cupo.HasValue && cupo.Value > 0)
                        {
                            var cantidades = await unitOfWork.Repository<ConsumoServicio>().Query()
                                .AsNoTracking()
                                .Where(c => c.IdLicencia == idLicencia.Value
                                    && c.Periodo == periodo
                                    && c.Servicio == "WhatsApp")
                                .Select(c => c.Cantidad)
                                .ToListAsync(cancellationToken);
                            var consumido = cantidades.Sum();
                            alertas.Add(new AlertaUmbralIA
                            {
                                Recurso = "cupo mensual de WhatsApp",
                                Porcentaje = consumido / (decimal)cupo.Value
                            });
                        }
                    }
                }

                var precios = IAPreciosSettings.From(configuration);
                if (precios.PresupuestoMensualUsdPorLicencia > 0m)
                {
                    var costo = await PresupuestoIAHelper.ObtenerCostoLicenciaAsync(
                        unitOfWork, idLicencia.Value, periodo, cancellationToken);
                    alertas.Add(new AlertaUmbralIA
                    {
                        Recurso = "presupuesto mensual de IA por licencia",
                        Porcentaje = costo / precios.PresupuestoMensualUsdPorLicencia
                    });
                }

                if (precios.PresupuestoMensualUsdGlobal > 0m && tenantAccessor != null)
                {
                    var costoGlobal = await PresupuestoIAHelper.ObtenerCostoGlobalAsync(
                        unitOfWork, tenantAccessor, periodo, cancellationToken);
                    alertas.Add(new AlertaUmbralIA
                    {
                        Recurso = "presupuesto global mensual de IA",
                        Porcentaje = costoGlobal / precios.PresupuestoMensualUsdGlobal
                    });
                }

                if (alertas.Count == 0)
                    return;

                var maxima = alertas.OrderByDescending(a => a.Porcentaje).First();
                if (maxima.Porcentaje >= 1m)
                {
                    logger.LogError(
                        "Consumo de IA alcanzó el 100% del {Recurso} (licencia {IdLicencia}, servicio {Servicio}, período {Periodo}, porcentaje {Porcentaje})",
                        maxima.Recurso, idLicencia.Value, servicio, periodo, Math.Round(maxima.Porcentaje, 4));
                    return;
                }

                if (maxima.Porcentaje >= UmbralAdvertencia)
                {
                    logger.LogWarning(
                        "Consumo de IA alcanzó el umbral del 80% del {Recurso} (licencia {IdLicencia}, servicio {Servicio}, período {Periodo}, porcentaje {Porcentaje})",
                        maxima.Recurso, idLicencia.Value, servicio, periodo, Math.Round(maxima.Porcentaje, 4));
                }
            }
            catch (Exception ex)
            {
                try
                {
                    logger.LogWarning(
                        ex,
                        "No se pudo evaluar alertas de consumo IA (licencia {IdLicencia}, servicio {Servicio})",
                        idLicencia, servicio);
                }
                catch
                {
                    // Nunca bloquear el registro de consumo por el logging.
                }
            }
        }

        public static string ClasificarEstado(decimal? porcentaje)
        {
            if (!porcentaje.HasValue)
                return "SinLimite";
            if (porcentaje.Value >= 1m)
                return "Agotado";
            if (porcentaje.Value >= UmbralAdvertencia)
                return "Alerta80";
            return "Normal";
        }
    }

    /// <summary>
    /// Estado de consumo, cupo del plan y presupuestos de IA para exponer al
    /// SuperAdmin/usuario sin ampliar el contrato existente de ConsumoResumenDto.
    /// </summary>
    public sealed class EstadoConsumoPresupuestoDto
    {
        public string Servicio { get; set; } = string.Empty;
        public string Periodo { get; set; } = string.Empty;
        public int Cantidad { get; set; }
        public long TokensEntrada { get; set; }
        public long TokensSalida { get; set; }
        public decimal CostoEstimadoUsd { get; set; }
        public int? CupoMes { get; set; }
        public int? ConsumoMes { get; set; }
        public decimal? PorcentajeCupo { get; set; }
        public string EstadoCupo { get; set; } = "SinLimite";
        public decimal PresupuestoMensualUsdPorLicencia { get; set; }
        public decimal? PorcentajePresupuestoPorLicencia { get; set; }
        public string EstadoPresupuestoPorLicencia { get; set; } = "SinLimite";
        public decimal PresupuestoMensualUsdGlobal { get; set; }
        public decimal? PorcentajePresupuestoGlobal { get; set; }
        public string EstadoPresupuestoGlobal { get; set; } = "SinLimite";
    }
}
