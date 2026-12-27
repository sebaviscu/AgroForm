using System.Globalization;
using System.Text.Json;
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
    /// Exportación contable/ARCA en CSV UTF-8 (BOM), XLSX y PDF resumen.
    /// Todos los formatos se generan desde el mismo dataset interno y comparten
    /// criterio con el cierre de campaña: las compras ya generan un Gasto de
    /// campaña, por lo que se listan como detalle informativo y no se suman dos
    /// veces. Gastos y compras son de campaña completa (no tienen campo/lote en
    /// el modelo); labores y ventas se filtran por campo/lote cuando aplica.
    /// </summary>
    public class ExportContableService : IExportContableService
    {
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

        public Task<OperationResult<ExportContableArchivoDto>> GenerarCsvAsync(
            int idCampania,
            int? idCampo = null,
            int? idLote = null,
            CancellationToken cancellationToken = default)
        {
            return GenerarAsync(
                idCampania,
                idCampo,
                idLote,
                ".csv",
                "text/csv; charset=utf-8",
                ExportContableCsvWriter.Generar,
                cancellationToken);
        }

        public Task<OperationResult<ExportContableArchivoDto>> GenerarXlsxAsync(
            int idCampania,
            int? idCampo = null,
            int? idLote = null,
            CancellationToken cancellationToken = default)
        {
            return GenerarAsync(
                idCampania,
                idCampo,
                idLote,
                ".xlsx",
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                ExportContableXlsxWriter.Generar,
                cancellationToken);
        }

        public Task<OperationResult<ExportContableArchivoDto>> GenerarPdfAsync(
            int idCampania,
            int? idCampo = null,
            int? idLote = null,
            CancellationToken cancellationToken = default)
        {
            return GenerarAsync(
                idCampania,
                idCampo,
                idLote,
                ".pdf",
                "application/pdf",
                ExportContablePdfWriter.Generar,
                cancellationToken);
        }

        private async Task<OperationResult<ExportContableArchivoDto>> GenerarAsync(
            int idCampania,
            int? idCampo,
            int? idLote,
            string extension,
            string contentType,
            Func<ExportContableDataset, byte[]> renderer,
            CancellationToken cancellationToken)
        {
            OperationResult<ExportContableDataset> datasetResult;
            try
            {
                datasetResult = await BuildDatasetAsync(idCampania, idCampo, idLote, cancellationToken);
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

            if (!datasetResult.Success || datasetResult.Data == null)
            {
                return OperationResult<ExportContableArchivoDto>.Failure(
                    datasetResult.ErrorMessage ?? "No se pudo generar la exportación contable.",
                    datasetResult.ErrorCode ?? "DATABASE_ERROR");
            }

            var data = datasetResult.Data;
            byte[] bytes;
            try
            {
                bytes = renderer(data);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error al renderizar la exportación contable ({Extension}) de la campaña {IdCampania}",
                    extension,
                    idCampania);
                return OperationResult<ExportContableArchivoDto>.Failure(
                    "No se pudo generar la exportación contable.", "GENERATION_ERROR");
            }

            var nombreArchivo =
                $"exportacion_contable_{data.Slug}_{data.Generado.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture)}{extension}";
            var formato = extension.TrimStart('.').ToLowerInvariant();

            // Auditoría persistente de la descarga: tenant, usuario, campaña,
            // filtros y archivo. No se devuelve el archivo si no se puede auditar.
            try
            {
                var filtros = idCampo.HasValue || idLote.HasValue
                    ? JsonSerializer.Serialize(new { idCampo, idLote })
                    : null;

                await _unitOfWork.Repository<AuditoriaExportacion>().AddAsync(new AuditoriaExportacion
                {
                    IdCampania = idCampania,
                    IdCampo = idCampo,
                    IdLote = idLote,
                    Formato = formato,
                    NombreArchivo = nombreArchivo,
                    FiltrosJson = filtros,
                    IdUsuario = _userContext.IdUsuario
                });
                await _unitOfWork.SaveAsync();
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "No se pudo registrar la auditoría de la exportación contable ({Formato}) de la campaña {IdCampania}",
                    formato,
                    idCampania);
                return OperationResult<ExportContableArchivoDto>.Failure(
                    "No se pudo registrar la auditoría de la exportación contable.", "AUDIT_ERROR");
            }

            _logger.LogInformation(
                "Exportación contable generada ({Formato}): licencia={IdLicencia}, campaña={IdCampania}, campo={IdCampo}, lote={IdLote}, usuario={Usuario}",
                formato, _userContext.IdLicencia, idCampania, idCampo, idLote, _userContext.UserName);

            return OperationResult<ExportContableArchivoDto>.SuccessResult(new ExportContableArchivoDto
            {
                Contenido = bytes,
                NombreArchivo = nombreArchivo,
                ContentType = contentType
            });
        }

        private async Task<OperationResult<ExportContableDataset>> BuildDatasetAsync(
            int idCampania,
            int? idCampo,
            int? idLote,
            CancellationToken cancellationToken)
        {
            if (!_userContext.IdLicencia.HasValue)
            {
                return OperationResult<ExportContableDataset>.Failure(
                    "No hay una licencia activa para exportar.", "NO_LICENSE");
            }

            if (idCampania <= 0)
            {
                return OperationResult<ExportContableDataset>.Failure(
                    "Seleccioná una campaña válida.", "VALIDATION_ERROR");
            }

            if (idCampo.HasValue && idCampo.Value <= 0)
            {
                return OperationResult<ExportContableDataset>.Failure(
                    "El campo seleccionado no es válido.", "VALIDATION_ERROR");
            }

            if (idLote.HasValue && idLote.Value <= 0)
            {
                return OperationResult<ExportContableDataset>.Failure(
                    "El lote seleccionado no es válido.", "VALIDATION_ERROR");
            }

            var campania = await _unitOfWork.Repository<Campania>().Query()
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == idCampania, cancellationToken);
            if (campania == null)
            {
                return OperationResult<ExportContableDataset>.Failure(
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
                    return OperationResult<ExportContableDataset>.Failure(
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
                    return OperationResult<ExportContableDataset>.Failure(
                        "El lote no existe o no pertenece a la campaña seleccionada.", "NOT_FOUND");
                }

                if (idCampo.HasValue && loteFiltro.IdCampo != idCampo.Value)
                {
                    return OperationResult<ExportContableDataset>.Failure(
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

            var labores = new List<ExportContableLaborFila>();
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
            var gastoFilas = gastos.Select(g => new ExportContableGastoFila
            {
                Tipo = g.TipoGasto.GetDisplayName(),
                Fecha = g.Fecha,
                Observacion = g.Observacion,
                Moneda = CodigoMoneda(g.IdMoneda),
                Costo = g.Costo,
                CostoARS = g.CostoARS,
                CostoUSD = g.CostoUSD
            }).ToList();

            var compras = await _unitOfWork.Repository<CompraProducto>().Query()
                .AsNoTracking()
                .Include(c => c.Detalles)
                    .ThenInclude(d => d.Producto)
                .Where(c => c.IdCampania == idCampania)
                .ToListAsync(cancellationToken);
            compras = compras.OrderBy(c => c.Fecha).ThenBy(c => c.Id).ToList();
            var compraFilas = new List<ExportContableCompraFila>();
            foreach (var compra in compras)
            {
                if (compra.Detalles.Count == 0)
                {
                    compraFilas.Add(new ExportContableCompraFila
                    {
                        Fecha = compra.Fecha,
                        Proveedor = compra.Proveedor,
                        NumeroComprobante = compra.NumeroComprobante,
                        NumeroRemito = compra.NumeroRemito,
                        FechaRemito = compra.FechaRemito,
                        TotalARS = compra.TotalARS,
                        TotalUSD = compra.TotalUSD,
                        Moneda = CodigoMoneda(compra.IdMoneda),
                        IdGasto = compra.IdGasto
                    });
                    continue;
                }

                foreach (var detalle in compra.Detalles.OrderBy(d => d.Id))
                {
                    compraFilas.Add(new ExportContableCompraFila
                    {
                        Fecha = compra.Fecha,
                        Proveedor = compra.Proveedor,
                        NumeroComprobante = compra.NumeroComprobante,
                        NumeroRemito = compra.NumeroRemito,
                        FechaRemito = compra.FechaRemito,
                        Producto = detalle.Producto?.Nombre,
                        RegistroSENASA = detalle.Producto?.RegistroSENASA,
                        PrincipioActivo = detalle.Producto?.PrincipioActivo,
                        CarenciaDias = detalle.Producto?.CarenciaDias,
                        PeriodoReingresoHoras = detalle.Producto?.PeriodoReingresoHoras,
                        Cantidad = detalle.Cantidad,
                        PrecioUnitario = detalle.PrecioUnitario,
                        Subtotal = detalle.Subtotal,
                        TotalARS = compra.TotalARS,
                        TotalUSD = compra.TotalUSD,
                        Moneda = CodigoMoneda(compra.IdMoneda),
                        IdGasto = compra.IdGasto
                    });
                }
            }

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
            var ventaFilas = ventas.Select(venta =>
            {
                var campoVenta = venta.Lote?.Campo?.Nombre;
                if (string.IsNullOrWhiteSpace(campoVenta) && venta.IdLote.HasValue)
                    campoVenta = lotePorId.GetValueOrDefault(venta.IdLote.Value)?.Campo?.Nombre;

                return new ExportContableVentaFila
                {
                    Fecha = venta.Fecha,
                    Cultivo = venta.Cultivo?.Nombre,
                    Lote = venta.Lote?.Nombre
                        ?? (venta.IdLote.HasValue ? lotePorId.GetValueOrDefault(venta.IdLote.Value)?.Nombre : null),
                    Campo = campoVenta,
                    Cantidad = venta.Cantidad,
                    Unidad = venta.Unidad == UnidadVentaGrano.Kilogramo ? "Kilogramo" : "Tonelada",
                    CantidadToneladas = venta.CantidadToneladas,
                    PrecioTonelada = venta.PrecioTonelada,
                    Moneda = CodigoMoneda(venta.IdMoneda),
                    PrecioToneladaARS = venta.PrecioToneladaARS,
                    PrecioToneladaUSD = venta.PrecioToneladaUSD,
                    TipoCambio = venta.TipoCambio,
                    TotalARS = venta.TotalARS,
                    TotalUSD = venta.TotalUSD,
                    Comprador = venta.Comprador,
                    Observacion = venta.Observacion
                };
            }).ToList();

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

            var porCultivo = new Dictionary<string, ExportContableCultivoTotales>(StringComparer.OrdinalIgnoreCase);
            ExportContableCultivoTotales ObtenerCultivo(string? nombre)
            {
                var clave = string.IsNullOrWhiteSpace(nombre) ? "Sin cultivo" : nombre.Trim();
                if (!porCultivo.TryGetValue(clave, out var acumulado))
                {
                    acumulado = new ExportContableCultivoTotales { Cultivo = clave };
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

            var totalesPorCultivo = porCultivo
                .OrderBy(kv => string.Equals(kv.Key, "General (gastos)", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                .ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
                .Select(kv => kv.Value)
                .ToList();

            var generado = TimeHelper.GetArgentinaTime();
            var campaniaNombre = string.IsNullOrWhiteSpace(campania.Nombre)
                ? $"Campaña {campania.Id}"
                : campania.Nombre.Trim();
            var campoNombre = campoFiltro?.Nombre
                ?? (loteFiltro != null ? lotePorId.GetValueOrDefault(loteFiltro.Id)?.Campo?.Nombre : null);
            var loteNombre = loteFiltro?.Nombre;

            var slug = new string(campaniaNombre
                .Select(c => char.IsLetterOrDigit(c) ? c : '_')
                .ToArray());
            if (slug.Length > 40)
                slug = slug[..40];

            return OperationResult<ExportContableDataset>.SuccessResult(new ExportContableDataset
            {
                IdCampania = idCampania,
                IdCampo = idCampo,
                IdLote = idLote,
                CampaniaNombre = campaniaNombre,
                CampoNombre = campoNombre,
                LoteNombre = loteNombre,
                Generado = generado,
                Slug = slug,
                Gastos = gastoFilas,
                Compras = compraFilas,
                Ventas = ventaFilas,
                Labores = labores,
                Totales = new ExportContableTotales
                {
                    LaboresARS = totalLaboresARS,
                    LaboresUSD = totalLaboresUSD,
                    GastosARS = totalGastosARS,
                    GastosUSD = totalGastosUSD,
                    ComprasARS = totalComprasARS,
                    ComprasUSD = totalComprasUSD,
                    CostosARS = totalCostosARS,
                    CostosUSD = totalCostosUSD,
                    IngresosARS = totalIngresosARS,
                    IngresosUSD = totalIngresosUSD,
                    MargenRealARS = margenRealARS,
                    MargenRealUSD = margenRealUSD
                },
                Resultados = new ExportContableResultados
                {
                    CantidadVentas = ventas.Count,
                    ToneladasVendidas = totalToneladas
                },
                TotalesPorCultivo = totalesPorCultivo
            });
        }

        private void AgregarLabores<T>(
            List<ExportContableLaborFila> destino,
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
                destino.Add(new ExportContableLaborFila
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
    }
}
