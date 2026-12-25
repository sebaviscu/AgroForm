using System.Globalization;
using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Caché reciente para edición/eliminación offline: últimos N días
    /// (default 7) y máximo M por tipo (default 50), de la licencia y campaña
    /// activas. Las consultas parten de los repositorios (query filters de
    /// tenant) y fallan cerrado si falta licencia o campaña activa.
    /// </summary>
    public class OfflineRecentService : IOfflineRecentService
    {
        public const int DiasCachePorDefecto = 7;
        public const int MaxPorTipoPorDefecto = 50;
        public const string ClaveConfigDias = "Offline:RecientesDias";
        public const string ClaveConfigMaxPorTipo = "Offline:RecientesMaxPorTipo";

        private static readonly IReadOnlyDictionary<string, string> EtiquetasTipo =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [TiposAdjuntoOperacion.Siembra] = "Siembra",
                [TiposAdjuntoOperacion.Pulverizacion] = "Pulverización",
                [TiposAdjuntoOperacion.Fertilizacion] = "Fertilización",
                [TiposAdjuntoOperacion.Cosecha] = "Cosecha",
                [TiposAdjuntoOperacion.Gasto] = "Gasto"
            };

        private readonly IUnitOfWork _unitOfWork;
        private readonly ILogger<OfflineRecentService> _logger;
        private readonly IUserContext _userContext;
        private readonly IConfiguration? _configuration;

        public OfflineRecentService(
            IUnitOfWork unitOfWork,
            ILogger<OfflineRecentService> logger,
            IUserContext userContext,
            IConfiguration? configuration = null)
        {
            _unitOfWork = unitOfWork;
            _logger = logger;
            _userContext = userContext;
            _configuration = configuration;
        }

        public async Task<OperationResult<List<OperacionRecienteOfflineDto>>> ObtenerRecientesAsync(
            int idCampania,
            CancellationToken ct = default)
        {
            if (!_userContext.IdLicencia.HasValue
                || !_userContext.IdCampaña.HasValue
                || idCampania <= 0
                || _userContext.IdCampaña.Value != idCampania)
            {
                return OperationResult<List<OperacionRecienteOfflineDto>>.SuccessResult(
                    new List<OperacionRecienteOfflineDto>());
            }

            try
            {
                var dias = LeerEnteroPositivo(ClaveConfigDias, DiasCachePorDefecto);
                var maxPorTipo = LeerEnteroPositivo(ClaveConfigMaxPorTipo, MaxPorTipoPorDefecto);
                var corte = TimeHelper.GetArgentinaTime().Date.AddDays(-dias);
                var fechaCorte = DateOnly.FromDateTime(corte);

                var siembras = await _unitOfWork.Repository<Siembra>().Query()
                    .AsNoTracking()
                    .Where(s => s.IdCampania == idCampania && s.Fecha >= corte)
                    .OrderByDescending(s => s.Fecha)
                    .ThenByDescending(s => s.Id)
                    .Take(maxPorTipo)
                    .ToListAsync(ct);

                var pulverizaciones = await _unitOfWork.Repository<Pulverizacion>().Query()
                    .AsNoTracking()
                    .Where(p => p.IdCampania == idCampania && p.Fecha >= corte)
                    .OrderByDescending(p => p.Fecha)
                    .ThenByDescending(p => p.Id)
                    .Take(maxPorTipo)
                    .ToListAsync(ct);

                var fertilizaciones = await _unitOfWork.Repository<Fertilizacion>().Query()
                    .AsNoTracking()
                    .Where(f => f.IdCampania == idCampania && f.Fecha >= corte)
                    .OrderByDescending(f => f.Fecha)
                    .ThenByDescending(f => f.Id)
                    .Take(maxPorTipo)
                    .ToListAsync(ct);

                var cosechas = await _unitOfWork.Repository<Cosecha>().Query()
                    .AsNoTracking()
                    .Where(c => c.IdCampania == idCampania && c.Fecha >= corte)
                    .OrderByDescending(c => c.Fecha)
                    .ThenByDescending(c => c.Id)
                    .Take(maxPorTipo)
                    .ToListAsync(ct);

                var gastos = await _unitOfWork.Repository<Gasto>().Query()
                    .AsNoTracking()
                    .Where(g => g.IdCampania == idCampania && g.Fecha >= fechaCorte)
                    .OrderByDescending(g => g.Fecha)
                    .ThenByDescending(g => g.Id)
                    .Take(maxPorTipo)
                    .ToListAsync(ct);

                var idsLotes = siembras.Select(s => s.IdLote)
                    .Concat(pulverizaciones.Select(p => p.IdLote))
                    .Concat(fertilizaciones.Select(f => f.IdLote))
                    .Concat(cosechas.Select(c => c.IdLote))
                    .Distinct()
                    .ToList();
                var nombresLotes = await CargarNombresLotesAsync(idsLotes, ct);

                var adjuntosSiembra = await CargarAdjuntosAsync(
                    TiposAdjuntoOperacion.Siembra, siembras.Select(s => s.Id).ToList(), ct);
                var adjuntosPulverizacion = await CargarAdjuntosAsync(
                    TiposAdjuntoOperacion.Pulverizacion, pulverizaciones.Select(p => p.Id).ToList(), ct);
                var adjuntosFertilizacion = await CargarAdjuntosAsync(
                    TiposAdjuntoOperacion.Fertilizacion, fertilizaciones.Select(f => f.Id).ToList(), ct);
                var adjuntosCosecha = await CargarAdjuntosAsync(
                    TiposAdjuntoOperacion.Cosecha, cosechas.Select(c => c.Id).ToList(), ct);
                var adjuntosGasto = await CargarAdjuntosAsync(
                    TiposAdjuntoOperacion.Gasto, gastos.Select(g => g.Id).ToList(), ct);

                var resultado = new List<(DateTime FechaOrden, OperacionRecienteOfflineDto Dto)>();
                resultado.AddRange(siembras.Select(s =>
                    (s.Fecha, MapSiembra(s, ObtenerNombreLote(nombresLotes, s.IdLote), adjuntosSiembra))));
                resultado.AddRange(pulverizaciones.Select(p =>
                    (p.Fecha, MapPulverizacion(p, ObtenerNombreLote(nombresLotes, p.IdLote), adjuntosPulverizacion))));
                resultado.AddRange(fertilizaciones.Select(f =>
                    (f.Fecha, MapFertilizacion(f, ObtenerNombreLote(nombresLotes, f.IdLote), adjuntosFertilizacion))));
                resultado.AddRange(cosechas.Select(c =>
                    (c.Fecha, MapCosecha(c, ObtenerNombreLote(nombresLotes, c.IdLote), adjuntosCosecha))));
                resultado.AddRange(gastos.Select(g =>
                    (g.Fecha.ToDateTime(TimeOnly.MinValue), MapGasto(g, adjuntosGasto))));

                return OperationResult<List<OperacionRecienteOfflineDto>>.SuccessResult(
                    resultado
                        .OrderByDescending(o => o.FechaOrden)
                        .ThenByDescending(o => o.Dto.Id)
                        .Select(o => o.Dto)
                        .ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener operaciones recientes offline para campaña {IdCampania}",
                    idCampania);
                return OperationResult<List<OperacionRecienteOfflineDto>>.Failure(
                    "No se pudieron cargar las operaciones recientes.", "DATABASE_ERROR");
            }
        }

        private int LeerEnteroPositivo(string clave, int porDefecto)
        {
            var valor = _configuration?[clave];
            return int.TryParse(valor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var numero)
                   && numero > 0
                ? numero
                : porDefecto;
        }

        private async Task<Dictionary<int, string>> CargarNombresLotesAsync(
            List<int> idsLotes,
            CancellationToken ct)
        {
            if (idsLotes.Count == 0)
                return new Dictionary<int, string>();

            var lotes = await _unitOfWork.Repository<Lote>().Query()
                .AsNoTracking()
                .Where(l => idsLotes.Contains(l.Id))
                .Select(l => new { l.Id, l.Nombre })
                .ToListAsync(ct);

            return lotes.ToDictionary(l => l.Id, l => l.Nombre);
        }

        private async Task<Dictionary<int, int>> CargarAdjuntosAsync(
            string tipo,
            List<int> ids,
            CancellationToken ct)
        {
            if (ids.Count == 0)
                return new Dictionary<int, int>();

            var filas = await _unitOfWork.Repository<AdjuntoOperacion>().Query()
                .AsNoTracking()
                .Where(a => a.TipoEntidad == tipo && ids.Contains(a.IdEntidad))
                .Select(a => new { a.IdEntidad, a.Id })
                .ToListAsync(ct);

            return filas
                .GroupBy(f => f.IdEntidad)
                .ToDictionary(g => g.Key, g => g.First().Id);
        }

        private static bool EsDolar(int idMoneda)
            => idMoneda == (int)Monedas.DolarOficial;

        private static string FormatearFecha(DateTime fecha)
            => fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        private static string FormatearFecha(DateOnly fecha)
            => fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        private static string ConstruirEtiqueta(string tipoEtiqueta, string detalle, string fecha)
            => $"{tipoEtiqueta} · {detalle} · {fecha}";

        private static string ObtenerNombreLote(Dictionary<int, string> nombresLotes, int idLote)
            => nombresLotes.TryGetValue(idLote, out var nombre) ? nombre : string.Empty;

        private static int? ObtenerAdjunto(Dictionary<int, int> adjuntos, int id)
            => adjuntos.TryGetValue(id, out var idAdjunto) ? idAdjunto : null;

        private static OperacionRecienteOfflineDto MapSiembra(
            Siembra s,
            string nombreLote,
            Dictionary<int, int> adjuntos)
        {
            var fecha = FormatearFecha(s.Fecha);
            var esDolar = EsDolar(s.IdMoneda);
            return new OperacionRecienteOfflineDto
            {
                Tipo = TiposAdjuntoOperacion.Siembra,
                Id = s.Id,
                IdTipoActividad = s.IdTipoActividad,
                Etiqueta = ConstruirEtiqueta(EtiquetasTipo[TiposAdjuntoOperacion.Siembra], nombreLote, fecha),
                Fecha = fecha,
                Costo = s.Costo,
                EsDolar = esDolar,
                Observacion = s.Observacion,
                IdLote = s.IdLote,
                IdCultivo = s.IdCultivo,
                IdCicloCultivo = s.IdCicloCultivo,
                TipoGasto = null,
                IdAdjunto = ObtenerAdjunto(adjuntos, s.Id),
                DatosEspecificos = new DatosEspecificosOfflineDto
                {
                    Costo = s.Costo,
                    EsDolar = esDolar,
                    IdCultivo = s.IdCultivo,
                    Superficie = s.Superficie,
                    IdUnidadSuperficie = s.IdUnidadSuperficie,
                    Densidad = s.Densidad,
                    IdUnidadDensidad = s.IdUnidadDensidad,
                    IdMetodoSiembra = s.IdMetodoSiembra,
                    IdProductoStock = s.IdProductoStock,
                    CantidadProductoStock = s.CantidadProductoStock,
                    IdDepositoStock = s.IdDepositoStock
                }
            };
        }

        private static OperacionRecienteOfflineDto MapPulverizacion(
            Pulverizacion p,
            string nombreLote,
            Dictionary<int, int> adjuntos)
        {
            var fecha = FormatearFecha(p.Fecha);
            var esDolar = EsDolar(p.IdMoneda);
            return new OperacionRecienteOfflineDto
            {
                Tipo = TiposAdjuntoOperacion.Pulverizacion,
                Id = p.Id,
                IdTipoActividad = p.IdTipoActividad,
                Etiqueta = ConstruirEtiqueta(EtiquetasTipo[TiposAdjuntoOperacion.Pulverizacion], nombreLote, fecha),
                Fecha = fecha,
                Costo = p.Costo,
                EsDolar = esDolar,
                Observacion = p.Observacion,
                IdLote = p.IdLote,
                IdCultivo = null,
                IdCicloCultivo = p.IdCicloCultivo,
                TipoGasto = null,
                IdAdjunto = ObtenerAdjunto(adjuntos, p.Id),
                DatosEspecificos = new DatosEspecificosOfflineDto
                {
                    Costo = p.Costo,
                    EsDolar = esDolar,
                    Volumen = p.Volumen,
                    IdUnidadVolumen = p.IdUnidadVolumen,
                    Dosis = p.Dosis,
                    IdUnidadDosis = p.IdUnidadDosis,
                    IdProductoAgroquimico = p.IdProductoAgroquimico,
                    CondicionesClimaticas = p.CondicionesClimaticas,
                    IdProductoStock = p.IdProductoStock,
                    CantidadProductoStock = p.CantidadProductoStock,
                    IdDepositoStock = p.IdDepositoStock
                }
            };
        }

        private static OperacionRecienteOfflineDto MapFertilizacion(
            Fertilizacion f,
            string nombreLote,
            Dictionary<int, int> adjuntos)
        {
            var fecha = FormatearFecha(f.Fecha);
            var esDolar = EsDolar(f.IdMoneda);
            return new OperacionRecienteOfflineDto
            {
                Tipo = TiposAdjuntoOperacion.Fertilizacion,
                Id = f.Id,
                IdTipoActividad = f.IdTipoActividad,
                Etiqueta = ConstruirEtiqueta(EtiquetasTipo[TiposAdjuntoOperacion.Fertilizacion], nombreLote, fecha),
                Fecha = fecha,
                Costo = f.Costo,
                EsDolar = esDolar,
                Observacion = f.Observacion,
                IdLote = f.IdLote,
                IdCultivo = null,
                IdCicloCultivo = f.IdCicloCultivo,
                TipoGasto = null,
                IdAdjunto = ObtenerAdjunto(adjuntos, f.Id),
                DatosEspecificos = new DatosEspecificosOfflineDto
                {
                    Costo = f.Costo,
                    EsDolar = esDolar,
                    Dosis = f.Dosis,
                    IdUnidadDosis = f.IdUnidadDosis,
                    Cantidad = f.Cantidad,
                    IdUnidadCantidad = f.IdUnidadCantidad,
                    IdNutriente = f.IdNutriente,
                    IdTipoFertilizante = f.IdTipoFertilizante,
                    IdMetodoAplicacion = f.IdMetodoAplicacion,
                    IdProductoStock = f.IdProductoStock,
                    CantidadProductoStock = f.CantidadProductoStock,
                    IdDepositoStock = f.IdDepositoStock
                }
            };
        }

        private static OperacionRecienteOfflineDto MapCosecha(
            Cosecha c,
            string nombreLote,
            Dictionary<int, int> adjuntos)
        {
            var fecha = FormatearFecha(c.Fecha);
            var esDolar = EsDolar(c.IdMoneda);
            return new OperacionRecienteOfflineDto
            {
                Tipo = TiposAdjuntoOperacion.Cosecha,
                Id = c.Id,
                IdTipoActividad = c.IdTipoActividad,
                Etiqueta = ConstruirEtiqueta(EtiquetasTipo[TiposAdjuntoOperacion.Cosecha], nombreLote, fecha),
                Fecha = fecha,
                Costo = c.Costo,
                EsDolar = esDolar,
                Observacion = c.Observacion,
                IdLote = c.IdLote,
                IdCultivo = c.IdCultivo,
                IdCicloCultivo = c.IdCicloCultivo,
                TipoGasto = null,
                IdAdjunto = ObtenerAdjunto(adjuntos, c.Id),
                DatosEspecificos = new DatosEspecificosOfflineDto
                {
                    Costo = c.Costo,
                    EsDolar = esDolar,
                    IdCultivo = c.IdCultivo,
                    Rendimiento = c.Rendimiento,
                    IdUnidadRendimiento = c.IdUnidadRendimiento,
                    HumedadGrano = c.HumedadGrano,
                    SuperficieCosechada = c.SuperficieCosechada,
                    IdUnidadSuperficieCosechada = c.IdUnidadSuperficieCosechada
                }
            };
        }

        private static OperacionRecienteOfflineDto MapGasto(
            Gasto g,
            Dictionary<int, int> adjuntos)
        {
            var fecha = FormatearFecha(g.Fecha);
            var esDolar = EsDolar(g.IdMoneda);
            return new OperacionRecienteOfflineDto
            {
                Tipo = TiposAdjuntoOperacion.Gasto,
                Id = g.Id,
                IdTipoActividad = null,
                Etiqueta = ConstruirEtiqueta(
                    EtiquetasTipo[TiposAdjuntoOperacion.Gasto],
                    g.TipoGasto.GetDisplayName(),
                    fecha),
                Fecha = fecha,
                Costo = g.Costo,
                EsDolar = esDolar,
                Observacion = g.Observacion,
                IdLote = null,
                IdCultivo = null,
                IdCicloCultivo = null,
                TipoGasto = (int)g.TipoGasto,
                IdAdjunto = ObtenerAdjunto(adjuntos, g.Id),
                DatosEspecificos = new DatosEspecificosOfflineDto
                {
                    Costo = g.Costo,
                    EsDolar = esDolar
                }
            };
        }
    }
}
