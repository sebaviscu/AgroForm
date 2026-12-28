using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.DolarApi;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Globalization;

namespace AgroForm.Web.Controllers
{
    [ApiController]
    [Route("api/automation")]
    [EnableRateLimiting("automation")]
    public class AutomationController : ControllerBase
    {
        private readonly ILogger<AutomationController> _logger;

        private readonly IDolarApiService _dolarService;
        private readonly IMonedaService _monedaService;
        private readonly ILluviaAutomaticaService _lluviaAutomaticaService;

        // API KEY para proteger endpoints
        private readonly IConfiguration _configuration;

        public AutomationController(
            ILogger<AutomationController> logger,
            IConfiguration configuration,
            IDolarApiService dolarApiService,
            IMonedaService monedaService,
            ILluviaAutomaticaService lluviaAutomaticaService)
        {
            _logger = logger;
            _configuration = configuration;

            _dolarService = dolarApiService;
            _monedaService = monedaService;
            _lluviaAutomaticaService = lluviaAutomaticaService;
        }

        /// <summary>
        /// Valida API KEY enviada desde Activepieces
        /// </summary>
        private bool IsAuthorized(string? apiKey)
        {
            var validApiKey = _configuration["Automation:ApiKey"];

            return ApiKeyComparer.IsMatch(apiKey, validApiKey);
        }

        /// <summary>
        /// Actualiza cotizaciones del dólar
        /// </summary>
        [HttpPost("dolar/actualizar")]
        [IgnoreAntiforgeryToken]
        public async Task<IActionResult> ActualizarDolar(
            [FromHeader(Name = "x-api-key")] string? apiKey)
        {
            if (!IsAuthorized(apiKey))
                return Unauthorized();

            try
            {
                _logger.LogInformation("Iniciando actualización de dólar - {Date}", TimeHelper.GetArgentinaTime());

                var result = await _dolarService.ObtenerCotizacionesAsync();

                if (!result.Success || result.Data == null)
                {
                    _logger.LogError("Error al obtener cotizaciones de DolarApi: {ErrorMessage}", result.ErrorMessage);
                    return StatusCode(500, new
                    {
                        ok = false,
                        error = "No se pudieron obtener las cotizaciones."
                    });
                }

                var actualizado = await _monedaService.ActualizarMonedasCotizacionAsync(result.Data);
                if (!actualizado)
                {
                    _logger.LogError("Error al actualizar las monedas con las cotizaciones de DolarApi.");
                    return StatusCode(500, new
                    {
                        ok = false,
                        error = "No se pudieron actualizar las cotizaciones."
                    });
                }

                var monedaActyual = await _monedaService.ObtenerTipoCambioActualAsync();

                return Ok(new
                {
                    ok = true,
                    message = "Cotizaciones actualizadas",
                    date = TimeHelper.GetArgentinaTime()
                });
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                _logger.LogError(ex, "Error actualizando cotizaciones");

                return StatusCode(500, new
                {
                    ok = false,
                    error = "Error interno al procesar la solicitud."
                });
            }
        }

        /// <summary>
        /// Genera resumen semanal
        /// </summary>
        [HttpPost("resumen/semanal")]
        [IgnoreAntiforgeryToken]
        public async Task<IActionResult> GenerarResumenSemanal(
            [FromHeader(Name = "x-api-key")] string? apiKey)
        {
            if (!IsAuthorized(apiKey))
                return Unauthorized();

            try
            {
                _logger.LogInformation("Generando resumen semanal - {Date}", TimeHelper.GetArgentinaTime());

                //await _resumenService.GenerarResumenSemanal();

                return Ok(new
                {
                    ok = true,
                    message = "Resumen semanal generado",
                    date = TimeHelper.GetArgentinaTime()
                });
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                _logger.LogError(ex, "Error generando resumen semanal");

                return StatusCode(500, new
                {
                    ok = false,
                    error = "Error interno al procesar la solicitud."
                });
            }
        }

        /// <summary>
        /// Consulta y registra la lluvia automática (Open-Meteo) del día o rango indicado.
        /// Sin parámetros procesa ayer en hora Argentina con notificaciones.
        /// </summary>
        [HttpPost("lluvia/consultar")]
        [IgnoreAntiforgeryToken]
        public async Task<IActionResult> ConsultarLluvia(
            [FromHeader(Name = "x-api-key")] string? apiKey,
            [FromQuery] string? fecha = null,
            [FromQuery] string? desde = null,
            [FromQuery] string? hasta = null,
            [FromQuery] int? idLicencia = null,
            [FromQuery] bool? notificar = null)
        {
            if (!IsAuthorized(apiKey))
                return Unauthorized();

            // Auditoría de invocaciones con la credencial global: sólo la
            // licencia solicitada, nunca la API key ni datos de la solicitud.
            _logger.LogInformation(
                "Invocación /api/automation/lluvia/consultar: idLicencia={IdLicencia}",
                idLicencia);

            try
            {
                var cancellationToken = HttpContext?.RequestAborted ?? CancellationToken.None;
                var hayFecha = !string.IsNullOrWhiteSpace(fecha);
                var hayDesde = !string.IsNullOrWhiteSpace(desde);
                var hayHasta = !string.IsNullOrWhiteSpace(hasta);

                if (hayFecha && (hayDesde || hayHasta))
                {
                    return BadRequest(new
                    {
                        success = false,
                        message = "No combine fecha con desde/hasta."
                    });
                }

                OperationResult<ResumenLluviaAutomaticaDto> result;

                if (hayFecha)
                {
                    if (!DateTime.TryParseExact(
                            fecha!.Trim(),
                            "yyyy-MM-dd",
                            CultureInfo.InvariantCulture,
                            DateTimeStyles.None,
                            out var fechaParsed))
                    {
                        return BadRequest(new
                        {
                            success = false,
                            message = "Formato de fecha inválido. Use yyyy-MM-dd."
                        });
                    }

                    result = await _lluviaAutomaticaService.ProcesarDiaAsync(
                        fechaParsed,
                        idLicencia,
                        notificar ?? true,
                        cancellationToken);
                }
                else if (hayDesde || hayHasta)
                {
                    if (!hayDesde || !hayHasta)
                    {
                        return BadRequest(new
                        {
                            success = false,
                            message = "Los parámetros 'desde' y 'hasta' son obligatorios en modo rango."
                        });
                    }

                    if (!DateTime.TryParseExact(
                            desde!.Trim(),
                            "yyyy-MM-dd",
                            CultureInfo.InvariantCulture,
                            DateTimeStyles.None,
                            out var desdeParsed)
                        || !DateTime.TryParseExact(
                            hasta!.Trim(),
                            "yyyy-MM-dd",
                            CultureInfo.InvariantCulture,
                            DateTimeStyles.None,
                            out var hastaParsed))
                    {
                        return BadRequest(new
                        {
                            success = false,
                            message = "Formato de fecha inválido. Use yyyy-MM-dd."
                        });
                    }

                    result = await _lluviaAutomaticaService.ProcesarRangoAsync(
                        desdeParsed,
                        hastaParsed,
                        idLicencia,
                        notificar ?? false,
                        cancellationToken);
                }
                else
                {
                    var ayer = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
                    result = await _lluviaAutomaticaService.ProcesarDiaAsync(
                        ayer,
                        idLicencia,
                        notificar ?? true,
                        cancellationToken);
                }

                if (!result.Success)
                {
                    if (result.ErrorCode == "VALIDATION_ERROR")
                    {
                        return BadRequest(new
                        {
                            success = false,
                            message = result.ErrorMessage
                        });
                    }

                    return StatusCode(500, new
                    {
                        success = false,
                        message = "No se pudo procesar la lluvia automática."
                    });
                }

                return Ok(new
                {
                    ok = true,
                    success = true,
                    message = "Lluvia consultada",
                    data = result.Data,
                    date = TimeHelper.GetArgentinaTime()
                });
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                _logger.LogError(ex, "Error al consultar lluvia");

                return StatusCode(500, new
                {
                    ok = false,
                    success = false,
                    error = "Error interno al procesar la solicitud.",
                    message = "Error interno al procesar la solicitud."
                });
            }
        }
    }
}
