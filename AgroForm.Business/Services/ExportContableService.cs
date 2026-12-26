using System.Globalization;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Exportación contable/ARCA en CSV UTF-8 (BOM), separador ';' y números
    /// con coma decimal es-AR. Incluye labores, gastos, compras (con remito y
    /// datos SENASA), ventas de grano no anuladas y totales conciliados con el
    /// cierre de campaña: las compras ya generan un Gasto de campaña, por lo
    /// que se listan como detalle informativo y no se suman dos veces.
    /// </summary>
    public class ExportContableService : IExportContableService
    {
        private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-AR");

        private readonly IUnitOfWork _unitOfWork;
        private readonly ILogger<ExportContableService> _logger;
        private readonly IUserContext _userContext;

        public ExportContableService(
            IUnitOfWork unitOfWork,
            ILogger<ExportContableService> logger,
            IUserContext userContext)
        {
            _unitOfWork = unitOfWork;
            _logger = logger;
            _userContext = userContext;
        }

        private sealed class LaborFila
        {
            public string Tipo { get; init; } = string.Empty;
            public DateTime Fecha { get; init; }
            public string? Cultivo { get; init; }
            public string Lote { get; init; } = string.Empty;
            public string Campo { get; init; } = string.Empty;
            public string Moneda { get; init; } = string.Empty;
            public decimal? Costo { get; init; }
            public decimal? CostoARS { get; init; }
            public decimal? CostoUSD { get; init; }
            public string? Observacion { get; init; }
        }

        private sealed class CultivoTotales
        {
            public decimal LaboresARS { get; set; }
            public decimal LaboresUSD { get; set; }
            public decimal GastosARS { get; set; }
            public decimal GastosUSD { get; set; }
            public decimal IngresosARS { get; set; }
            public decimal IngresosUSD { get; set; }
        }

        public async Task<OperationResult<ExportContableArchivoDto>> GenerarCsvAsync(
            int idCampania,
            int? idCampo = null,
            int? idLote = null,
            CancellationToken cancellationToken = default)
        {
            try
            {
                if (!_userContext.IdLicencia.HasValue)
                {
                    return OperationResult<ExportContableArchivoDto>.Failure(
                        "No hay una licencia activa para exportar.", "NO_LICENSE");
                }

                if (idCampania <= 0)
                {
                    return OperationResult<ExportContableArchivoDto>.Failure(
                        "Seleccioná una campaña válida.", "VALIDATION_ERROR");
                }

                if (idCampo.HasValue && idCampo.Value <= 0)
                {
                    return OperationResult<ExportContableArchivoDto>.Failure(
                        "El campo seleccionado no es válido.", "VALIDATION_ERROR");
                }

                if (idLote.HasValue && idLote.Value <= 0)
                {
                    return OperationResult<ExportContableArchivoDto>.Failure(
                        "El lote seleccionado no es válido.", "VALIDATION_ERROR");
                }

                var campania = await _unitOfWork.Repository<Campania>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(c => c.Id == idCampania, cancellationToken);
                if (campania == null)
                {
                    return OperationResult<ExportContableArchivoDto>.Failure(
                        "La campaña no existe o no pertenece a su licencia.", "NOT_FOUND");
                }

                Campo? campoFiltro = null;
                if (idCampo.HasValue)
                {
                    campoFiltro = await _unitOfWork.Repository<Campo>().Query()
                        .AsNoTracking()
                        .FirstOrDefaultAsync(c => c.Id == idCampo.Value, cancellationToken);
                    if (campoFiltro == null)
                    {
                        return OperationResult<ExportContableArchivoDto>.Failure(
                            "El campo no existe o no pertenece a su licencia.", "NOT_FOUND");
                    }
                }

                var lotesCampania = await _unitOfWork.Repository<Lote>().Query()
                    .AsNoTracking()
                    .Include(l => l.Campo)
                    .Where(l => l.IdCampania == idCampania)
                    .ToListAsync(cancellationToken);

                Lote? loteFiltro = null;
                if (idLote.HasValue)
                {
                    loteFiltro = lotesCampania.FirstOrDefault(l => l.Id == idLote.Value);
                    if (loteFiltro == null)
                    {
                        return OperationResult<ExportContableArchivoDto>.Failure(
                            "El lote no existe o no pertenece a la campaña seleccionada.", "NOT_FOUND");
                    }

                    if (idCampo.HasValue && loteFiltro.IdCampo != idCampo.Value)
                    {
                        return OperationResult<ExportContableArchivoDto>.Failure(
                            "El lote no pertenece al campo seleccionado.", "NOT_FOUND");
                    }
                }

                var lotesPermitidos = lotesCampania.AsEnumerable();
                if (campoFiltro != null)
                    lotesPermitidos = lotesPermitidos.Where(l => l.IdCampo == campoFiltro.Id);
                if (loteFiltro != null)
                    lotesPermitidos = lotesPermitidos.Where(l => l.Id == loteFiltro.Id);

                var lotesExportados = lotesPermitidos.ToList();
                var idsLotes = lotesExportados.Select(l => l.Id).ToList();
                var lotePorId = lotesCampania.ToDictionary(l => l.Id);

                var ciclos = await _unitOfWork.Repository<CicloCultivo>().Query()
                    .AsNoTracking()
                    .Include(c => c.Cultivo)
                    .Where(c => c.IdCampania == idCampania)
                    .ToListAsync(cancellationToken);
                var cicloPorId = ciclos.ToDictionary(c => c.Id);

                var labores = new List<LaborFila>();
                if (idsLotes.Count > 0)
                {
                    var siembras = await _unitOfWork.Repository<Siembra>().Query().AsNoTracking()
                        .Where(x => x.IdCampania == idCampania && idsLotes.Contains(x.IdLote))
                        .ToListAsync(cancellationToken);
                    AgregarLabores(labores, siembras, "Siembra", lotePorId, cicloPorId);

                    var riegos = await _unitOfWork.Repository<Riego>().Query().AsNoTracking()
                        .Where(x => x.IdCampania == idCampania && idsLotes.Contains(x.IdLote))
                        .ToListAsync(cancellationToken);
                    AgregarLabores(labores, riegos, "Riego", lotePorId, cicloPorId);

                    var fertilizaciones = await _unitOfWork.Repository<Fertilizacion>().Query().AsNoTracking()
                        .Where(x => x.IdCampania == idCampania && idsLotes.Contains(x.IdLote))
                        .ToListAsync(cancellationToken);
                    AgregarLabores(labores, fertilizaciones, "Fertilización", lotePorId, cicloPorId);

                    var pulverizaciones = await _unitOfWork.Repository<Pulverizacion>().Query().AsNoTracking()
                        .Where(x => x.IdCampania == idCampania && idsLotes.Contains(x.IdLote))
                        .ToListAsync(cancellationToken);
                    AgregarLabores(labores, pulverizaciones, "Pulverización", lotePorId, cicloPorId);

                    var monitoreos = await _unitOfWork.Repository<Monitoreo>().Query().AsNoTracking()
                        .Where(x => x.IdCampania == idCampania && idsLotes.Contains(x.IdLote))
                        .ToListAsync(cancellationToken);
                    AgregarLabores(labores, monitoreos, "Monitoreo", lotePorId, cicloPorId);

                    var analisis = await _unitOfWork.Repository<AnalisisSuelo>().Query().AsNoTracking()
                        .Where(x => x.IdCampania == idCampania && idsLotes.Contains(x.IdLote))
                        .ToListAsync(cancellationToken);
                    AgregarLabores(labores, analisis, "Análisis de suelo", lotePorId, cicloPorId);

                    var cosechas = await _unitOfWork.Repository<Cosecha>().Query().AsNoTracking()
                        .Where(x => x.IdCampania == idCampania && idsLotes.Contains(x.IdLote))
                        .ToListAsync(cancellationToken);
                    AgregarLabores(labores, cosechas, "Cosecha", lotePorId, cicloPorId);

                    var otras = await _unitOfWork.Repository<OtraLabor>().Query().AsNoTracking()
                        .Where(x => x.IdCampania == idCampania && idsLotes.Contains(x.IdLote))
                        .ToListAsync(cancellationToken);
                    AgregarLabores(labores, otras, "Otras labores", lotePorId, cicloPorId);

                    var acopios = await _unitOfWork.Repository<Acopio>().Query().AsNoTracking()
                        .Where(x => x.IdCampania == idCampania && idsLotes.Contains(x.IdLote))
                        .ToListAsync(cancellationToken);
                    AgregarLabores(labores, acopios, "Acopio", lotePorId, cicloPorId);
                }

                labores = labores
                    .OrderBy(l => l.Fecha)
                    .ThenBy(l => l.Tipo, StringComparer.Ordinal)
                    .ThenBy(l => l.Lote, StringComparer.Ordinal)
                    .ToList();

                var gastos = await _unitOfWork.Repository<Gasto>().Query()
                    .AsNoTracking()
                    .Where(g => g.IdCampania == idCampania)
                    .ToListAsync(cancellationToken);
                gastos = gastos.OrderBy(g => g.Fecha).ThenBy(g => g.Id).ToList();

                var compras = await _unitOfWork.Repository<CompraProducto>().Query()
                    .AsNoTracking()
                    .Include(c => c.Detalles)
                        .ThenInclude(d => d.Producto)
                    .Where(c => c.IdCampania == idCampania)
                    .ToListAsync(cancellationToken);
                compras = compras.OrderBy(c => c.Fecha).ThenBy(c => c.Id).ToList();

                var ventas = await _unitOfWork.Repository<VentaGrano>().Query()
                    .AsNoTracking()
                    .Include(v => v.Cultivo)
                    .Include(v => v.Lote)
                        .ThenInclude(l => l.Campo)
                    .Where(v => v.IdCampania == idCampania && !v.Anulada)
                    .ToListAsync(cancellationToken);

                if (campoFiltro != null || loteFiltro != null)
                {
                    // Las ventas sin lote son de nivel campaña: no se imputan a
                    // un campo/lote para no duplicar ingresos entre reportes.
                    ventas = ventas
                        .Where(v => v.IdLote.HasValue && idsLotes.Contains(v.IdLote.Value))
                        .ToList();
                }

                ventas = ventas.OrderBy(v => v.Fecha).ThenBy(v => v.Id).ToList();

                var totalLaboresARS = labores.Sum(l => l.CostoARS ?? 0m);
                var totalLaboresUSD = labores.Sum(l => l.CostoUSD ?? 0m);
                var totalGastosARS = gastos.Sum(g => g.CostoARS ?? 0m);
                var totalGastosUSD = gastos.Sum(g => g.CostoUSD ?? 0m);
                var totalComprasARS = compras.Sum(c => c.TotalARS);
                var totalComprasUSD = compras.Sum(c => c.TotalUSD);
                var totalCostosARS = totalLaboresARS + totalGastosARS;
                var totalCostosUSD = totalLaboresUSD + totalGastosUSD;
                var totalIngresosARS = ventas.Sum(v => v.TotalARS);
                var totalIngresosUSD = ventas.Sum(v => v.TotalUSD);
                var totalToneladas = ventas.Sum(v => v.CantidadToneladas);
                var margenRealARS = totalIngresosARS - totalCostosARS;
                var margenRealUSD = totalIngresosUSD - totalCostosUSD;

                var porCultivo = new Dictionary<string, CultivoTotales>(StringComparer.OrdinalIgnoreCase);
                CultivoTotales ObtenerCultivo(string? nombre)
                {
                    var clave = string.IsNullOrWhiteSpace(nombre) ? "Sin cultivo" : nombre.Trim();
                    if (!porCultivo.TryGetValue(clave, out var acumulado))
                    {
                        acumulado = new CultivoTotales();
                        porCultivo[clave] = acumulado;
                    }
                    return acumulado;
                }

                foreach (var labor in labores)
                {
                    var acumulado = ObtenerCultivo(labor.Cultivo);
                    acumulado.LaboresARS += labor.CostoARS ?? 0m;
                    acumulado.LaboresUSD += labor.CostoUSD ?? 0m;
                }

                foreach (var venta in ventas)
                {
                    var acumulado = ObtenerCultivo(venta.Cultivo?.Nombre);
                    acumulado.IngresosARS += venta.TotalARS;
                    acumulado.IngresosUSD += venta.TotalUSD;
                }

                if (gastos.Count > 0)
                {
                    var general = ObtenerCultivo("General (gastos)");
                    general.GastosARS += totalGastosARS;
                    general.GastosUSD += totalGastosUSD;
                }

                var generado = TimeHelper.GetArgentinaTime();
                var sb = new StringBuilder();

                void Fila(params string?[] campos)
                {
                    for (var i = 0; i < campos.Length; i++)
                    {
                        if (i > 0)
                            sb.Append(';');
                        sb.Append(EscaparCsv(campos[i]));
                    }
                    sb.Append("\r\n");
                }

                void Vacia() => sb.Append("\r\n");

                var campaniaNombre = string.IsNullOrWhiteSpace(campania.Nombre) ? $"Campaña {campania.Id}" : campania.Nombre.Trim();
                var campoNombre = campoFiltro?.Nombre
                    ?? (loteFiltro != null ? lotePorId.GetValueOrDefault(loteFiltro.Id)?.Campo?.Nombre : null);
                var loteNombre = loteFiltro?.Nombre;

                Fila("Exportación contable - RindeCampo");
                Fila("Campaña", campaniaNombre);
                Fila("Campo", campoNombre ?? "Todos");
                Fila("Lote", loteNombre ?? "Todos");
                Fila("Generado", generado.ToString("dd/MM/yyyy HH:mm", Cultura));
                Fila("Formato", "CSV UTF-8 (BOM), separador ';', decimales coma es-AR");
                Vacia();

                Fila("GASTOS");
                Fila("Tipo", "Fecha", "Observacion", "Moneda", "Costo", "CostoARS", "CostoUSD");
                foreach (var gasto in gastos)
                {
                    Fila(
                        gasto.TipoGasto.GetDisplayName(),
                        gasto.Fecha.ToString("dd/MM/yyyy", Cultura),
                        gasto.Observacion,
                        CodigoMoneda(gasto.IdMoneda),
                        Numero(gasto.Costo),
                        Numero(gasto.CostoARS),
                        Numero(gasto.CostoUSD));
                }
                Vacia();

                Fila("COMPRAS");
                Fila("Fecha", "Proveedor", "NumeroComprobante", "NumeroRemito", "FechaRemito", "Producto",
                    "RegistroSENASA", "PrincipioActivo", "CarenciaDias", "PeriodoReingresoHoras",
                    "Cantidad", "PrecioUnitario", "Subtotal", "TotalARS", "TotalUSD", "Moneda", "IdGasto");
                foreach (var compra in compras)
                {
                    if (compra.Detalles.Count == 0)
                    {
                        Fila(
                            compra.Fecha.ToString("dd/MM/yyyy", Cultura),
                            compra.Proveedor,
                            compra.NumeroComprobante,
                            compra.NumeroRemito,
                            compra.FechaRemito?.ToString("dd/MM/yyyy", Cultura) ?? string.Empty,
                            string.Empty,
                            string.Empty,
                            string.Empty,
                            string.Empty,
                            string.Empty,
                            string.Empty,
                            string.Empty,
                            string.Empty,
                            Numero(compra.TotalARS),
                            Numero(compra.TotalUSD),
                            CodigoMoneda(compra.IdMoneda),
                            compra.IdGasto?.ToString(Cultura) ?? string.Empty);
                        continue;
                    }

                    foreach (var detalle in compra.Detalles.OrderBy(d => d.Id))
                    {
                        Fila(
                            compra.Fecha.ToString("dd/MM/yyyy", Cultura),
                            compra.Proveedor,
                            compra.NumeroComprobante,
                            compra.NumeroRemito,
                            compra.FechaRemito?.ToString("dd/MM/yyyy", Cultura) ?? string.Empty,
                            detalle.Producto?.Nombre,
                            detalle.Producto?.RegistroSENASA,
                            detalle.Producto?.PrincipioActivo,
                            detalle.Producto?.CarenciaDias?.ToString(Cultura) ?? string.Empty,
                            detalle.Producto?.PeriodoReingresoHoras?.ToString(Cultura) ?? string.Empty,
                            Numero(detalle.Cantidad),
                            Numero(detalle.PrecioUnitario),
                            Numero(detalle.Subtotal),
                            Numero(compra.TotalARS),
                            Numero(compra.TotalUSD),
                            CodigoMoneda(compra.IdMoneda),
                            compra.IdGasto?.ToString(Cultura) ?? string.Empty);
                    }
                }
                Vacia();

                Fila("VENTAS DE GRANOS");
                Fila("Fecha", "Cultivo", "Lote", "Campo", "Cantidad", "Unidad", "CantidadToneladas",
                    "PrecioTonelada", "Moneda", "PrecioToneladaARS", "PrecioToneladaUSD", "TipoCambio",
                    "TotalARS", "TotalUSD", "Comprador", "Observacion");
                foreach (var venta in ventas)
                {
                    var campoVenta = venta.Lote?.Campo?.Nombre;
                    if (string.IsNullOrWhiteSpace(campoVenta) && venta.IdLote.HasValue)
                        campoVenta = lotePorId.GetValueOrDefault(venta.IdLote.Value)?.Campo?.Nombre;

                    Fila(
                        venta.Fecha.ToString("dd/MM/yyyy", Cultura),
                        venta.Cultivo?.Nombre,
                        venta.Lote?.Nombre ?? (venta.IdLote.HasValue ? lotePorId.GetValueOrDefault(venta.IdLote.Value)?.Nombre : null),
                        campoVenta,
                        Numero(venta.Cantidad),
                        venta.Unidad == UnidadVentaGrano.Kilogramo ? "Kilogramo" : "Tonelada",
                        Numero(venta.CantidadToneladas),
                        Numero(venta.PrecioTonelada),
                        CodigoMoneda(venta.IdMoneda),
                        Numero(venta.PrecioToneladaARS),
                        Numero(venta.PrecioToneladaUSD),
                        Numero(venta.TipoCambio),
                        Numero(venta.TotalARS),
                        Numero(venta.TotalUSD),
                        venta.Comprador,
                        venta.Observacion);
                }
                Vacia();

                Fila("LABORES");
                Fila("Tipo", "Fecha", "Cultivo", "Lote", "Campo", "Moneda", "Costo", "CostoARS", "CostoUSD", "Observacion");
                foreach (var labor in labores)
                {
                    Fila(
                        labor.Tipo,
                        labor.Fecha.ToString("dd/MM/yyyy", Cultura),
                        labor.Cultivo,
                        labor.Lote,
                        labor.Campo,
                        labor.Moneda,
                        Numero(labor.Costo),
                        Numero(labor.CostoARS),
                        Numero(labor.CostoUSD),
                        labor.Observacion);
                }
                Vacia();

                Fila("TOTALES");
                Fila("Concepto", "ARS", "USD");
                Fila("Total labores", Numero(totalLaboresARS), Numero(totalLaboresUSD));
                Fila("Total gastos", Numero(totalGastosARS), Numero(totalGastosUSD));
                Fila("Total compras (informativo, ya incluidas en gastos)", Numero(totalComprasARS), Numero(totalComprasUSD));
                Fila("Total costos (labores + gastos)", Numero(totalCostosARS), Numero(totalCostosUSD));
                Fila("Total ingresos", Numero(totalIngresosARS), Numero(totalIngresosUSD));
                Fila("Margen real", Numero(margenRealARS), Numero(margenRealUSD));
                Vacia();

                Fila("RESULTADOS");
                Fila("Metrica", "Valor");
                Fila("Cantidad de ventas", ventas.Count.ToString(Cultura));
                Fila("Toneladas vendidas", Numero(totalToneladas));
                Vacia();

                Fila("TOTALES POR CULTIVO");
                Fila("Cultivo", "LaboresARS", "LaboresUSD", "GastosARS", "GastosUSD",
                    "IngresosARS", "IngresosUSD", "MargenARS", "MargenUSD");
                foreach (var (cultivo, totales) in porCultivo
                    .OrderBy(kv => string.Equals(kv.Key, "General (gastos)", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                    .ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase))
                {
                    var margenARS = totales.IngresosARS - totales.LaboresARS - totales.GastosARS;
                    var margenUSD = totales.IngresosUSD - totales.LaboresUSD - totales.GastosUSD;
                    Fila(
                        cultivo,
                        Numero(totales.LaboresARS),
                        Numero(totales.LaboresUSD),
                        Numero(totales.GastosARS),
                        Numero(totales.GastosUSD),
                        Numero(totales.IngresosARS),
                        Numero(totales.IngresosUSD),
                        Numero(margenARS),
                        Numero(margenUSD));
                }

                var bytes = Encoding.UTF8.GetPreamble()
                    .Concat(Encoding.UTF8.GetBytes(sb.ToString()))
                    .ToArray();

                var slug = new string(campaniaNombre
                    .Select(c => char.IsLetterOrDigit(c) ? c : '_')
                    .ToArray());
                if (slug.Length > 40)
                    slug = slug[..40];

                var nombreArchivo = $"exportacion_contable_{slug}_{generado.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture)}.csv";

                _logger.LogInformation(
                    "Exportación contable generada: licencia={IdLicencia}, campaña={IdCampania}, campo={IdCampo}, lote={IdLote}, usuario={Usuario}",
                    _userContext.IdLicencia, idCampania, idCampo, idLote, _userContext.UserName);

                return OperationResult<ExportContableArchivoDto>.SuccessResult(new ExportContableArchivoDto
                {
                    Contenido = bytes,
                    NombreArchivo = nombreArchivo,
                    ContentType = "text/csv; charset=utf-8"
                });
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al generar la exportación contable de la campaña {IdCampania}", idCampania);
                return OperationResult<ExportContableArchivoDto>.Failure(
                    "No se pudo generar la exportación contable.", "DATABASE_ERROR");
            }
        }

        private void AgregarLabores<T>(
            List<LaborFila> destino,
            IEnumerable<T> labores,
            string tipo,
            IReadOnlyDictionary<int, Lote> lotePorId,
            IReadOnlyDictionary<int, CicloCultivo> cicloPorId)
            where T : ILabor
        {
            foreach (var labor in labores)
            {
                var lote = lotePorId.GetValueOrDefault(labor.IdLote);
                var ciclo = cicloPorId.GetValueOrDefault(IdCiclo(labor));
                destino.Add(new LaborFila
                {
                    Tipo = tipo,
                    Fecha = labor.Fecha,
                    Cultivo = ciclo?.Cultivo?.Nombre,
                    Lote = lote?.Nombre ?? $"Lote {labor.IdLote}",
                    Campo = lote?.Campo?.Nombre ?? string.Empty,
                    Moneda = CodigoMoneda(labor.IdMoneda),
                    Costo = labor.Costo,
                    CostoARS = labor.CostoARS,
                    CostoUSD = labor.CostoUSD,
                    Observacion = labor.Observacion
                });
            }
        }

        private static int IdCiclo(ILabor labor) => labor switch
        {
            Siembra s => s.IdCicloCultivo,
            Riego r => r.IdCicloCultivo,
            Fertilizacion f => f.IdCicloCultivo,
            Pulverizacion p => p.IdCicloCultivo,
            Monitoreo m => m.IdCicloCultivo,
            AnalisisSuelo a => a.IdCicloCultivo,
            Cosecha c => c.IdCicloCultivo,
            OtraLabor o => o.IdCicloCultivo,
            Acopio ac => ac.IdCicloCultivo,
            _ => 0
        };

        private static string CodigoMoneda(int idMoneda)
            => idMoneda == (int)Monedas.DolarOficial ? "USD" : "ARS";

        private static string Numero(decimal? valor)
            => valor.HasValue ? valor.Value.ToString("0.00", Cultura) : string.Empty;

        private static string EscaparCsv(string? valor)
        {
            if (string.IsNullOrEmpty(valor))
                return string.Empty;

            // Mitiga inyección de fórmulas CSV al abrir en Excel/Sheets,
            // sin alterar números negativos válidos.
            var texto = valor;
            if (texto.Length > 0
                && (texto[0] == '=' || texto[0] == '+' || texto[0] == '-' || texto[0] == '@')
                && !(texto[0] != '@' && texto[0] != '='
                     && (decimal.TryParse(texto, NumberStyles.Number, Cultura, out _)
                         || decimal.TryParse(texto, NumberStyles.Number, CultureInfo.InvariantCulture, out _))))
                texto = "'" + texto;

            if (texto.Contains(';') || texto.Contains('"') || texto.Contains('\n') || texto.Contains('\r'))
                return "\"" + texto.Replace("\"", "\"\"") + "\"";

            return texto;
        }
    }
}
