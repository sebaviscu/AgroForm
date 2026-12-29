using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Business.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Services
{
    public class CierreCampaniaService : ServiceBase<ReporteCierreCampania>, ICierreCampaniaService
    {
        private readonly IGenericRepository<Campania> _campaniaRepo;
        private readonly IGenericRepository<Acopio> _acopioRepo;
        private readonly IPdfService _pdfService;
        private readonly IPlanLicenciaService _planLicenciaService;

        public CierreCampaniaService(
            IUnitOfWork unitOfWork,
            ILogger<ServiceBase<ReporteCierreCampania>> logger,
            IUserContext userContext,
            IPdfService pdfService,
            IPlanLicenciaService planLicenciaService)
            : base(unitOfWork, logger, userContext)
        {
            _campaniaRepo = unitOfWork.Repository<Campania>();
            _acopioRepo = unitOfWork.Repository<Acopio>();
            _pdfService = pdfService;
            _planLicenciaService = planLicenciaService;
        }

        public async Task<OperationResult<ReporteCierreCampania>> GetByIdCampania(int idCampania)
        {
            if (AlcanceClienteAsesor.EsUsuarioAcotado(_userContext))
            {
                var validacionAcceso = await ValidarAccesoCampaniaClienteAsync(idCampania);
                if (!validacionAcceso.Success)
                {
                    return OperationResult<ReporteCierreCampania>.Failure(
                        validacionAcceso.ErrorMessage, validacionAcceso.ErrorCode);
                }
            }

            var query = GetQuery().AsQueryable().Where(_ => _.IdCampania == idCampania);
            var reporte = await query.FirstOrDefaultAsync();
            if (reporte == null)
            {
                return OperationResult<ReporteCierreCampania>.Failure("No se encontro reporte", "NOT_FOUND");
            }
            return OperationResult<ReporteCierreCampania>.SuccessResult(reporte);
        }

        public async Task<OperationResult<ReporteCierreCampania>> GenerarReporteCierreAsync(int idCampania)
        {
            if (AlcanceClienteAsesor.EsUsuarioAcotado(_userContext))
            {
                return OperationResult<ReporteCierreCampania>.Failure(
                    AlcanceClienteAsesor.MensajeSinPermisoEscritura, "FORBIDDEN");
            }

            // Valida que la campaña pertenezca a la licencia y el límite de un
            // cierre/PDF por campaña del Plan Gratuito antes de reemplazar el existente.
            var validacionPlan = await _planLicenciaService.ValidarPdfCierreCampaniaAsync(idCampania);
            if (!validacionPlan.Success)
            {
                return OperationResult<ReporteCierreCampania>.Failure(
                    validacionPlan.ErrorMessage, validacionPlan.ErrorCode);
            }

            var reportesExistentes = await GetQuery()
                .Where(r => r.IdCampania == idCampania)
                .Select(r => r.Id)
                .ToListAsync();

            if (reportesExistentes.Any())
            {
                var deleteResult = await base.DeleteRangeAsync(reportesExistentes);
                if (!deleteResult.Success)
                {
                    return OperationResult<ReporteCierreCampania>.Failure(deleteResult.ErrorMessage, deleteResult.ErrorCode);
                }
            }

            var campania = await _campaniaRepo.Query()
                .Include(c => c.Lotes)
                    .ThenInclude(l => l.AnalisisSuelos)
                .Include(c => c.Lotes)
                    .ThenInclude(l => l.Cosechas)
                        .ThenInclude(c => c.Cultivo)
                .Include(c => c.Lotes)
                    .ThenInclude(l => l.Fertilizaciones)
                .Include(c => c.Lotes)
                    .ThenInclude(l => l.Monitoreos)
                .Include(c => c.Lotes)
                    .ThenInclude(l => l.OtrasLabores)
                .Include(c => c.Lotes)
                    .ThenInclude(l => l.Acopios)
                .Include(c => c.Lotes)
                    .ThenInclude(l => l.Siembras)
                        .ThenInclude(l => l.Cultivo)
                .Include(c => c.Lotes)
                    .ThenInclude(l => l.Riegos)
                .Include(c => c.Lotes)
                    .ThenInclude(l => l.Pulverizaciones)
                .Include(c => c.Lotes)
                    .ThenInclude(l => l.Campo)
                    .ThenInclude(l => l.RegistrosClima)
                .Include(c => c.Lotes)
                    .ThenInclude(l => l.CicloCultivos)
                        .ThenInclude(cc => cc.Cultivo)
                .Include(_ => _.Gastos)
                .FirstOrDefaultAsync(c => c.Id == idCampania);

            if (campania == null) throw new Exception("Campaña no encontrada");

            var hoy = TimeHelper.GetArgentinaTime();

            var reporte = new ReporteCierreCampania
            {
                IdCampania = idCampania,
                NombreCampania = campania.Nombre,
                FechaInicio = campania.FechaInicio,
                FechaFin = hoy,
                FechaCreacion = hoy
            };

            CalcularDatosGeneralesAsync(campania, reporte);
            CalcularDatosPorCultivoAsync(campania, reporte);
            CalcularDatosPorCampoAsync(campania, reporte);
            CalcularDatosClimaticosAsync(campania, reporte);
            CalcularDatosGastosAsync(campania, reporte);
            await CalcularDatosAcopioAsync(idCampania, reporte);
            await CalcularMargenAsync(idCampania, campania, reporte);

            // cambiar estado campania
            campania.EstadosCampania = EstadosCamapaña.Finalizada;
            campania.FechaFin = hoy;
            await _campaniaRepo.UpdateAsync(campania);

            var result = await base.CreateAsync(reporte);

            if (!result.Success)
            {
                return OperationResult<ReporteCierreCampania>.Failure(result.ErrorMessage, result.ErrorCode);
            }

            return OperationResult<ReporteCierreCampania>.SuccessResult(result.Data);
        }

        private void CalcularDatosGeneralesAsync(Campania campania, ReporteCierreCampania reporte)
        {
            var lotes = campania.Lotes.ToList();

            // Obtener cosechas para calcular producción
            var cosechas = lotes.SelectMany(_ => _.Cosechas).ToList();
            reporte.ToneladasProducidas = cosechas.Sum(c => c.Rendimiento * c.SuperficieCosechada) ?? 0;


            // Superficie y producción
            reporte.SuperficieTotalHa = cosechas.Sum(c => c.SuperficieCosechada) ?? 0;


            reporte.CostoCosechasArs = cosechas.Sum(_ => _.CostoARS.GetValueOrDefault());
            reporte.CostoCosechasUsd = cosechas.Sum(_ => _.CostoUSD.GetValueOrDefault());

            var analisisSuelo = lotes.SelectMany(_ => _.AnalisisSuelos).ToList();
            reporte.AnalisisSueloArs = analisisSuelo.Sum(_ => _.CostoARS.GetValueOrDefault());
            reporte.AnalisisSueloUsd = analisisSuelo.Sum(_ => _.CostoUSD.GetValueOrDefault());

            var riegos = lotes.SelectMany(_ => _.Riegos).ToList();
            reporte.CostoRiegosArs = riegos.Sum(_ => _.CostoARS.GetValueOrDefault());
            reporte.CostoRiegosUsd = riegos.Sum(_ => _.CostoUSD.GetValueOrDefault());

            var Siembras = lotes.SelectMany(_ => _.Siembras).ToList();
            reporte.CostoSiembrasArs = Siembras.Sum(_ => _.CostoARS.GetValueOrDefault());
            reporte.CostoSiembrasUsd = Siembras.Sum(_ => _.CostoUSD.GetValueOrDefault());

            var Fertilizaciones = lotes.SelectMany(_ => _.Fertilizaciones).ToList();
            reporte.CostoFertilizantesArs = Fertilizaciones.Sum(_ => _.CostoARS.GetValueOrDefault());
            reporte.CostoFertilizantesUsd = Fertilizaciones.Sum(_ => _.CostoUSD.GetValueOrDefault());

            var OtrasLabores = lotes.SelectMany(_ => _.OtrasLabores).ToList();
            reporte.CostoOtrasLaboresArs = OtrasLabores.Sum(_ => _.CostoARS.GetValueOrDefault());
            reporte.CostoOtrasLaboresUsd = OtrasLabores.Sum(_ => _.CostoUSD.GetValueOrDefault());

            var acopios = lotes.SelectMany(_ => _.Acopios).ToList();
            reporte.CostoAcopiosArs = acopios.Sum(_ => _.CostoARS.GetValueOrDefault());
            reporte.CostoAcopiosUsd = acopios.Sum(_ => _.CostoUSD.GetValueOrDefault());

            var Pulverizaciones = lotes.SelectMany(_ => _.Pulverizaciones).ToList();
            reporte.CostoPulverizacionesArs = Pulverizaciones.Sum(_ => _.CostoARS.GetValueOrDefault());
            reporte.CostoPulverizacionesUsd = Pulverizaciones.Sum(_ => _.CostoUSD.GetValueOrDefault());

            var Monitoreos = lotes.SelectMany(_ => _.Monitoreos).ToList();
            reporte.CostoMonitoreosArs = Monitoreos.Sum(_ => _.CostoARS.GetValueOrDefault());
            reporte.CostoMonitoreosUsd = Monitoreos.Sum(_ => _.CostoUSD.GetValueOrDefault());

            // Costos
            reporte.CostoPorHaArs = reporte.SuperficieTotalHa > 0 ? reporte.CostoTotalArs / reporte.SuperficieTotalHa : 0;
            reporte.CostoPorToneladaArs = reporte.ToneladasProducidas > 0 ? reporte.CostoTotalArs / reporte.ToneladasProducidas : 0;
            reporte.CostoPorHaUsd = reporte.SuperficieTotalHa > 0 ? reporte.CostoTotalUsd / reporte.SuperficieTotalHa : 0;
            reporte.CostoPorToneladaUsd = reporte.ToneladasProducidas > 0 ? reporte.CostoTotalUsd / reporte.ToneladasProducidas : 0;

            reporte.RendimientoPromedioHa = reporte.SuperficieTotalHa > 0 ? reporte.ToneladasProducidas / reporte.SuperficieTotalHa : 0;

        }

        private void CalcularDatosPorCultivoAsync(Campania campania, ReporteCierreCampania reporte)
        {
            var lotes = campania.Lotes.ToList();
            var Siembras = lotes.SelectMany(_ => _.Siembras).ToList();

            var cultivos = Siembras
                .Where(x => x.Cultivo != null)
                .GroupBy(x => x.Cultivo)
                .ToList();

            var resumenCultivos = new List<ResumenCultivo>();

            foreach (var grupo in cultivos)
            {
                var lotesGrupo = grupo.Select(x => x.Lote).ToList();
                var laboresGrupo = lotesGrupo.SelectMany(l => l.Cosechas).ToList();
                var superficieTotal = lotesGrupo.Sum(l => l.SuperficieHectareas ?? 0);
                var toneladasTotal = laboresGrupo.Sum(c => c.Rendimiento * c.SuperficieCosechada) ?? 0;
                var rendimiento = toneladasTotal > 0 && superficieTotal > 0 ? toneladasTotal / superficieTotal : 0;

                var resumen = new ResumenCultivo
                {
                    NombreCultivo = $"Cultivo {grupo.Key.Nombre}",
                    SuperficieHa = superficieTotal,
                    ToneladasProducidas = toneladasTotal,
                    CostoTotalArs = laboresGrupo.Sum(l => l.CostoARS ?? 0),
                    CostoTotalUsd = laboresGrupo.Sum(l => l.CostoUSD ?? 0),
                    RendimientoHa = rendimiento
                };

                resumenCultivos.Add(resumen);
            }

            reporte.ResumenPorCultivoJson = JsonSerializer.Serialize(resumenCultivos);
        }

        private void CalcularDatosPorCampoAsync(Campania campania, ReporteCierreCampania reporte)
        {
            var campos = campania.Lotes
                .Where(l => l.Campo != null)
                .GroupBy(l => l.Campo)
                .ToList();

            var resumenCampos = new List<ResumenCampo>();

            foreach (var grupo in campos)
            {
                var campo = grupo.Key;
                var lotesCampo = grupo.ToList();

                var resumen = new ResumenCampo
                {
                    IdCampo = campo.Id,
                    NombreCampo = campo.Nombre,
                    SuperficieHa = lotesCampo.Sum(l => l.SuperficieHectareas ?? 0),
                    ToneladasProducidas = lotesCampo
                        .SelectMany(l => l.Cosechas)
                        .Sum(c => c.Rendimiento * c.SuperficieCosechada) ?? 0,
                    CostoTotalArs = lotesCampo.Sum(l => l.CostoTotalLaboresArs),
                    CostoTotalUsd = lotesCampo.Sum(l => l.CostoTotalLaboresUsd),
                    Lotes = lotesCampo.SelectMany(l => ObtenerResumenLotesPorCiclo(l)).ToList()
                };

                resumenCampos.Add(resumen);
            }

            reporte.ResumenPorCampoJson = JsonSerializer.Serialize(resumenCampos);
        }

        private List<ResumenLote> ObtenerResumenLotesPorCiclo(Lote lote)
        {
            var resultados = new List<ResumenLote>();

            // Si el lote tiene ciclos de cultivo, crear un ResumenLote por cada ciclo
            if (lote.CicloCultivos != null && lote.CicloCultivos.Any())
            {
                foreach (var ciclo in lote.CicloCultivos)
                {
                    // Filtrar cosechas y siembras que pertenecen a este ciclo
                    var cosechasCiclo = lote.Cosechas.Where(c => c.IdCicloCultivo == ciclo.Id).ToList();
                    var siembrasCiclo = lote.Siembras.Where(s => s.IdCicloCultivo == ciclo.Id).ToList();

                    var toneladasProducidas = cosechasCiclo.Sum(c => c.Rendimiento * c.SuperficieCosechada) ?? 0;
                    var superficieSembrada = siembrasCiclo.Any() ? siembrasCiclo.Sum(s => s.Superficie ?? 0) : lote.SuperficieHectareas ?? 0;
                    var superficieCosechada = cosechasCiclo.Sum(c => c.SuperficieCosechada) ?? 0;
                    var superficieEfectiva = superficieCosechada > 0 ? superficieCosechada : superficieSembrada;

                    // Calcular costos del ciclo filtrando por IdCicloCultivo
                    var costosArs = cosechasCiclo.Sum(c => c.CostoARS ?? 0)
                                  + siembrasCiclo.Sum(s => s.CostoARS ?? 0)
                                  + lote.Riegos.Where(r => r.IdCicloCultivo == ciclo.Id).Sum(r => r.CostoARS ?? 0)
                                  + lote.Fertilizaciones.Where(f => f.IdCicloCultivo == ciclo.Id).Sum(f => f.CostoARS ?? 0)
                                  + lote.Pulverizaciones.Where(p => p.IdCicloCultivo == ciclo.Id).Sum(p => p.CostoARS ?? 0)
                                  + lote.Monitoreos.Where(m => m.IdCicloCultivo == ciclo.Id).Sum(m => m.CostoARS ?? 0)
                                  + lote.AnalisisSuelos.Where(a => a.IdCicloCultivo == ciclo.Id).Sum(a => a.CostoARS ?? 0)
                                  + lote.OtrasLabores.Where(o => o.IdCicloCultivo == ciclo.Id).Sum(o => o.CostoARS ?? 0)
                                  + lote.Acopios.Where(a => a.IdCicloCultivo == ciclo.Id).Sum(a => a.CostoARS ?? 0);

                    var costosUsd = cosechasCiclo.Sum(c => c.CostoUSD ?? 0)
                                  + siembrasCiclo.Sum(s => s.CostoUSD ?? 0)
                                  + lote.Riegos.Where(r => r.IdCicloCultivo == ciclo.Id).Sum(r => r.CostoUSD ?? 0)
                                  + lote.Fertilizaciones.Where(f => f.IdCicloCultivo == ciclo.Id).Sum(f => f.CostoUSD ?? 0)
                                  + lote.Pulverizaciones.Where(p => p.IdCicloCultivo == ciclo.Id).Sum(p => p.CostoUSD ?? 0)
                                  + lote.Monitoreos.Where(m => m.IdCicloCultivo == ciclo.Id).Sum(m => m.CostoUSD ?? 0)
                                  + lote.AnalisisSuelos.Where(a => a.IdCicloCultivo == ciclo.Id).Sum(a => a.CostoUSD ?? 0)
                                  + lote.OtrasLabores.Where(o => o.IdCicloCultivo == ciclo.Id).Sum(o => o.CostoUSD ?? 0)
                                  + lote.Acopios.Where(a => a.IdCicloCultivo == ciclo.Id).Sum(a => a.CostoUSD ?? 0);

                    var epocaDisplay = ciclo.Epoca != null ? ciclo.Epoca.GetDisplayName() : null;

                    resultados.Add(new ResumenLote
                    {
                        NombreLote = lote.Nombre,
                        Cultivo = ciclo.Cultivo?.Nombre ?? "Sin cultivo",
                        Epoca = epocaDisplay,
                        IdCicloCultivo = ciclo.Id,
                        SuperficieHa = superficieEfectiva > 0 ? superficieEfectiva : lote.SuperficieHectareas ?? 0,
                        ToneladasProducidas = toneladasProducidas,
                        CostoTotalArs = costosArs,
                        CostoTotalUsd = costosUsd,
                        RendimientoHa = superficieEfectiva > 0 ? toneladasProducidas / superficieEfectiva : 0
                    });
                }
            }
            else
            {
                // Fallback: si no hay ciclos, usar el comportamiento anterior
                resultados.Add(new ResumenLote
                {
                    NombreLote = lote.Nombre,
                    Cultivo = lote.Siembras.FirstOrDefault()?.Cultivo?.Nombre ?? "Sin cultivo",
                    SuperficieHa = lote.SuperficieHectareas ?? 0,
                    ToneladasProducidas = lote.Cosechas.Sum(c => c.Rendimiento * c.SuperficieCosechada) ?? 0,
                    CostoTotalArs = lote.CostoTotalLaboresArs,
                    CostoTotalUsd = lote.CostoTotalLaboresUsd,
                    RendimientoHa = lote.SuperficieHectareas > 0 ?
                        (lote.Cosechas.Sum(c => c.Rendimiento * c.SuperficieCosechada) ?? 0) / lote.SuperficieHectareas ?? 0 : 0
                });
            }

            return resultados;
        }

        private void CalcularDatosClimaticosAsync(Campania campania, ReporteCierreCampania reporte)
        {
            var campos = campania.Lotes.Select(l => l.Campo).ToList();
            var registrosClima = campos.SelectMany(l => l.RegistrosClima).ToList();

            var idsCampos = campos.Select(c => c.Id).Distinct().ToList();

            var todosLosMeses = GenerarMesesEntreFechas(campania.FechaInicio.AddMonths(-11), reporte.FechaFin);

            var lluviasExistentes = registrosClima
                .GroupBy(r => new
                {
                    IdCampo = r.IdCampo,
                    Mes = r.Fecha.ToString("MM-yyyy")
                })
                .Select(g => new ResumenClima()
                {
                    IdCampo = g.Key.IdCampo,
                    Mes = g.Key.Mes,
                    Lluvia = g.Sum(r => r.Milimetros)
                })
                .ToList();

            var lluviasCompletas = new List<ResumenClima>();

            foreach (var idCampo in idsCampos)
            {
                foreach (var mes in todosLosMeses)
                {
                    var registroExistente = lluviasExistentes
                        .FirstOrDefault(r => r.IdCampo == idCampo && r.Mes == mes);

                    if (registroExistente != null)
                    {
                        lluviasCompletas.Add(registroExistente);
                    }
                    else
                    {
                        lluviasCompletas.Add(new ResumenClima()
                        {
                            IdCampo = idCampo,
                            Mes = mes,
                            Lluvia = 0
                        });
                    }
                }
            }

            reporte.LluviasPorMesJson = JsonSerializer.Serialize(lluviasCompletas);

            var eventosExtremos = registrosClima
                .Where(r => r.TipoClima != TipoClima.Lluvia)
                .Select(r => new ResumenEventoExtremo()
                {
                    IdCampo = r.IdCampo,
                    Fecha = r.Fecha,
                    Tipo = r.TipoClima.ToString()
                })
                .ToList();

            reporte.EventosExtremosJson = JsonSerializer.Serialize(eventosExtremos);
        }

        private List<string> GenerarMesesEntreFechas(DateTime fechaInicio, DateTime fechaFin)
        {
            var meses = new List<string>();
            var fechaActual = new DateTime(fechaInicio.Year, fechaInicio.Month, 1);
            var fechaFinMes = new DateTime(fechaFin.Year, fechaFin.Month, 1);

            while (fechaActual <= fechaFinMes)
            {
                meses.Add(fechaActual.ToString("MM-yyyy"));
                fechaActual = fechaActual.AddMonths(1);
            }

            return meses;
        }

        private void CalcularDatosGastosAsync(Campania campania, ReporteCierreCampania reporte)
        {
            var gastos = campania.Gastos.ToList();


            // CostoARS/CostoUSD son nullable en el modelo (gastos legacy o cargados
            // sin costo): un gasto sin costo suma 0 y no debe romper el cierre.
            reporte.GastosTotalesArs = gastos.Sum(r => r.CostoARS.GetValueOrDefault());
            reporte.GastosTotalesUsd = gastos.Sum(r => r.CostoUSD.GetValueOrDefault());

            var gastosAgrupados = gastos
                .GroupBy(r => r.TipoGasto.GetDisplayName())
                .Select(g => new
                {
                    Categoria = g.Key,
                    CostoArs = g.Sum(r => r.CostoARS.GetValueOrDefault()),
                    CostoUsd = g.Sum(r => r.CostoUSD.GetValueOrDefault())
                })
                .ToList();

            reporte.GastosPorCategoriaJson = JsonSerializer.Serialize(gastosAgrupados);
        }

        private async Task CalcularMargenAsync(int idCampania, Campania campania, ReporteCierreCampania reporte)
        {
            reporte.PrecioConfigurado = false;
            reporte.MargenDisponible = false;
            reporte.MargenBrutoARS = null;
            reporte.MargenBrutoUSD = null;
            reporte.RentabilidadProyectada = null;
            reporte.MensajeMargen = null;
            reporte.ToneladasVendidas = 0m;
            reporte.CantidadVentas = 0;
            reporte.IngresoRealARS = null;
            reporte.IngresoRealUSD = null;
            reporte.MargenRealARS = null;
            reporte.MargenRealUSD = null;
            reporte.RentabilidadReal = null;

            // El costo total del margen incluye labores y gastos de la campaña
            // (las compras de insumos ya están como Gasto, sin doble conteo).
            var costoTotalArs = reporte.CostoTotalArs + reporte.GastosTotalesArs;
            var costoTotalUsd = reporte.CostoTotalUsd + reporte.GastosTotalesUsd;

            // Ingresos reales: ventas de grano no anuladas de la campaña.
            var ventas = await _unitOfWork.Repository<VentaGrano>().Query()
                .AsNoTracking()
                .Where(v => v.IdCampania == idCampania && !v.Anulada)
                .ToListAsync();
            if (ventas.Count > 0)
            {
                var ingresoRealArs = Math.Round(ventas.Sum(v => v.TotalARS), 2);
                var ingresoRealUsd = Math.Round(ventas.Sum(v => v.TotalUSD), 2);
                reporte.CantidadVentas = ventas.Count;
                reporte.ToneladasVendidas = Math.Round(ventas.Sum(v => v.CantidadToneladas), 2);
                reporte.IngresoRealARS = ingresoRealArs;
                reporte.IngresoRealUSD = ingresoRealUsd;
                reporte.MargenRealARS = Math.Round(ingresoRealArs - costoTotalArs, 2);
                reporte.MargenRealUSD = Math.Round(ingresoRealUsd - costoTotalUsd, 2);
                if (costoTotalArs > 0)
                    reporte.RentabilidadReal = Math.Round((ingresoRealArs - costoTotalArs) / costoTotalArs * 100, 1);
            }

            // Misma lógica que ReportService.BuildCostosRentabilidad: producción
            // por cultivo de la campaña valuada con los PrecioGrano configurados.
            var produccionPorCultivo = new Dictionary<int, decimal>();
            foreach (var lote in campania.Lotes)
            {
                foreach (var ciclo in lote.CicloCultivos)
                {
                    foreach (var cosecha in lote.Cosechas.Where(c => c.IdCicloCultivo == ciclo.Id))
                    {
                        if (!cosecha.Rendimiento.HasValue)
                            continue;

                        var superficie = cosecha.SuperficieCosechada ?? lote.SuperficieHectareas ?? 0m;
                        if (superficie <= 0)
                            continue;

                        produccionPorCultivo[ciclo.IdCultivo] =
                            produccionPorCultivo.GetValueOrDefault(ciclo.IdCultivo)
                            + cosecha.Rendimiento.Value * superficie;
                    }
                }
            }

            if (produccionPorCultivo.Count == 0)
            {
                reporte.MensajeMargen = "Sin cosechas con rendimiento para calcular el margen.";
                return;
            }

            var cultivos = produccionPorCultivo.Keys.ToList();
            var precios = await _unitOfWork.Repository<PrecioGrano>().Query()
                .AsNoTracking()
                .Where(p => p.IdCampania == idCampania && cultivos.Contains(p.IdCultivo))
                .ToListAsync();

            var preciosPorCultivo = new Dictionary<int, PrecioGrano>();
            foreach (var precio in precios)
                preciosPorCultivo[precio.IdCultivo] = precio;

            decimal ingresoARS = 0m;
            decimal ingresoUSD = 0m;
            foreach (var (idCultivo, produccion) in produccionPorCultivo)
            {
                if (!preciosPorCultivo.TryGetValue(idCultivo, out var precio))
                {
                    reporte.MensajeMargen = "Falta configurar el precio de grano para la campaña y cultivo del reporte.";
                    return;
                }

                ingresoARS += produccion * precio.PrecioToneladaARS;
                ingresoUSD += produccion * precio.PrecioToneladaUSD;
            }

            reporte.PrecioConfigurado = true;
            reporte.MargenDisponible = true;
            reporte.MensajeMargen = null;
            reporte.MargenBrutoARS = Math.Round(ingresoARS - costoTotalArs, 2);
            reporte.MargenBrutoUSD = Math.Round(ingresoUSD - costoTotalUsd, 2);

            if (costoTotalArs > 0)
                reporte.RentabilidadProyectada = Math.Round((ingresoARS - costoTotalArs) / costoTotalArs * 100, 1);
        }

        private async Task CalcularDatosAcopioAsync(int idCampania, ReporteCierreCampania reporte)
        {
            var acopios = await _acopioRepo.Query()
                .Where(a => a.IdCampania == idCampania)
                .Include(a => a.Cultivo)
                .Include(a => a.Lote)
                    .ThenInclude(l => l.Campo)
                .Include(a => a.CicloCultivo)
                .OrderBy(a => a.TipoAcopio)
                .ThenBy(a => a.Codigo)
                .ToListAsync();

            var resumenAcopios = new List<ResumenAcopio>();

            foreach (var a in acopios)
            {
                var epoca = a.CicloCultivo?.Epoca;

                resumenAcopios.Add(new ResumenAcopio
                {
                    TipoAcopio = a.TipoAcopio.GetDisplayName(),
                    Codigo = a.Codigo,
                    Cultivo = a.Cultivo?.Nombre ?? "Sin cultivo",
                    Lote = a.Lote?.Nombre ?? string.Empty,
                    Campo = a.Lote?.Campo?.Nombre ?? string.Empty,
                    Epoca = epoca != null ? epoca.GetDisplayName() : null,
                    Fecha = a.Fecha,
                    FechaIngreso = a.FechaIngreso,
                    CantidadActualTn = a.CantidadActualTn,
                    CapacidadTotalTn = a.CapacidadTotalTn,
                    HumedadGrano = a.HumedadGrano,
                    Estado = a.Estado,
                    Ubicacion = a.Ubicacion,
                    Observacion = a.Observacion,
                    CostoARS = a.CostoARS.GetValueOrDefault(),
                    CostoUSD = a.CostoUSD.GetValueOrDefault(),
                    Longitud = a.Longitud,
                    Diametro = a.Diametro,
                    FechaEmbolsado = a.FechaEmbolsado,
                    TipoSilo = a.TipoSilo,
                    Aireacion = a.Aireacion,
                    TemperaturaGrano = a.TemperaturaGrano,
                    Empresa = a.Empresa,
                    NumeroContrato = a.NumeroContrato,
                    TarifaAlmacenaje = a.TarifaAlmacenaje
                });
            }

            reporte.ResumenAcopioJson = JsonSerializer.Serialize(resumenAcopios);
        }

        public async Task<OperationResult<byte[]>> GenerarPdfReporteAsync(ReporteCierreCampania reporteCierreCampania)
        {
            if (AlcanceClienteAsesor.EsUsuarioAcotado(_userContext))
            {
                if (reporteCierreCampania == null
                    || reporteCierreCampania.IdLicencia != _userContext.IdLicencia)
                {
                    return OperationResult<byte[]>.Failure(
                        AlcanceClienteAsesor.MensajeNoEncontrado, "NOT_FOUND");
                }

                var validacionAcceso = await ValidarAccesoCampaniaClienteAsync(reporteCierreCampania.IdCampania);
                if (!validacionAcceso.Success)
                {
                    return OperationResult<byte[]>.Failure(
                        validacionAcceso.ErrorMessage, validacionAcceso.ErrorCode);
                }
            }

            var validacionPlan = await _planLicenciaService.ValidarPdfCierreCampaniaAsync(reporteCierreCampania.IdCampania);
            if (!validacionPlan.Success)
            {
                return OperationResult<byte[]>.Failure(
                    validacionPlan.ErrorMessage, validacionPlan.ErrorCode);
            }

            var marca = await ObtenerMarcaAsesorAsync(
                reporteCierreCampania.IdLicencia,
                reporteCierreCampania.IdCampania);
            return await _pdfService.GenerarPdfCierreCampaniaAsync(reporteCierreCampania, marca);
        }


        public async Task<OperationResult<byte[]>> GenerarPdfReporteAsync(int idReporte)
        {
            var reporte = await base.GetQuery().FirstOrDefaultAsync(_ => _.Id == idReporte);

            if (reporte == null)
            {
                if (AlcanceClienteAsesor.EsUsuarioAcotado(_userContext))
                {
                    return OperationResult<byte[]>.Failure(
                        AlcanceClienteAsesor.MensajeNoEncontrado, "NOT_FOUND");
                }

                throw new Exception("No existe reporte creado");
            }

            if (AlcanceClienteAsesor.EsUsuarioAcotado(_userContext))
            {
                if (reporte.IdLicencia != _userContext.IdLicencia)
                {
                    return OperationResult<byte[]>.Failure(
                        AlcanceClienteAsesor.MensajeNoEncontrado, "NOT_FOUND");
                }

                var validacionAcceso = await ValidarAccesoCampaniaClienteAsync(reporte.IdCampania);
                if (!validacionAcceso.Success)
                {
                    return OperationResult<byte[]>.Failure(
                        validacionAcceso.ErrorMessage, validacionAcceso.ErrorCode);
                }
            }

            var validacionPlan = await _planLicenciaService.ValidarPdfCierreCampaniaAsync(reporte.IdCampania);
            if (!validacionPlan.Success)
            {
                return OperationResult<byte[]>.Failure(
                    validacionPlan.ErrorMessage, validacionPlan.ErrorCode);
            }

            var marca = await ObtenerMarcaAsesorAsync(reporte.IdLicencia, reporte.IdCampania);
            return await _pdfService.GenerarPdfCierreCampaniaAsync(reporte, marca);
        }

        private async Task<OperationResult> ValidarAccesoCampaniaClienteAsync(int idCampania)
        {
            var idCliente = AlcanceClienteAsesor.ObtenerIdCliente(_userContext);
            if (!idCliente.HasValue || !_userContext.IdLicencia.HasValue)
            {
                return OperationResult.Failure(
                    AlcanceClienteAsesor.MensajeNoEncontrado, "NOT_FOUND");
            }

            var campania = await _campaniaRepo.Query()
                .AsNoTracking()
                .Include(c => c.Lotes)
                    .ThenInclude(l => l.Campo)
                .FirstOrDefaultAsync(c => c.Id == idCampania && c.IdLicencia == _userContext.IdLicencia.Value);

            if (campania == null || campania.Lotes == null || campania.Lotes.Count == 0)
            {
                return OperationResult.Failure(
                    AlcanceClienteAsesor.MensajeNoEncontrado, "NOT_FOUND");
            }

            // El cierre es de toda la campaña: solo es visible para el cliente
            // si todos los lotes de la campaña son suyos.
            var exclusivaCliente = campania.Lotes.All(
                l => l.Campo != null && l.Campo.IdClienteAsesor == idCliente.Value);
            if (!exclusivaCliente)
            {
                return OperationResult.Failure(
                    AlcanceClienteAsesor.MensajeNoEncontrado, "NOT_FOUND");
            }

            return OperationResult.SuccessResult();
        }

        public override async Task<OperationResult<ReporteCierreCampania>> CreateAsync(ReporteCierreCampania entity)
        {
            if (AlcanceClienteAsesor.EsUsuarioAcotado(_userContext))
                return AlcanceClienteAsesor.FalloEscritura<ReporteCierreCampania>();

            return await base.CreateAsync(entity);
        }

        public override async Task<OperationResult<ReporteCierreCampania>> UpdateAsync(ReporteCierreCampania entity)
        {
            if (AlcanceClienteAsesor.EsUsuarioAcotado(_userContext))
                return AlcanceClienteAsesor.FalloEscritura<ReporteCierreCampania>();

            return await base.UpdateAsync(entity);
        }

        public override async Task<OperationResult> DeleteAsync(int id)
        {
            if (AlcanceClienteAsesor.EsUsuarioAcotado(_userContext))
                return AlcanceClienteAsesor.FalloEscritura();

            return await base.DeleteAsync(id);
        }

        private async Task<MarcaAsesor?> ObtenerMarcaAsesorAsync(int? idLicencia, int? idCampania = null)
        {
            var licenciaId = idLicencia ?? _userContext.IdLicencia;
            if (!licenciaId.HasValue)
                return null;

            var licencia = await _unitOfWork.Repository<Licencia>().Query()
                .AsNoTracking()
                .FirstOrDefaultAsync(l => l.Id == licenciaId.Value);

            // La marca propia solo se aplica si el plan de la licencia la
            // habilita (catálogo + fallback legacy). Licencia inexistente falla cerrado.
            if (licencia == null)
                return null;

            // La resolución de marca por cliente se hace solo desde el alcance
            // validado de la campaña del reporte (campaña exclusiva de un único
            // cliente). Si es compartida o no hay datos, aplica la marca de la
            // licencia. No se acepta IdClienteAsesor desde el request.
            int? idClienteExclusivo = null;
            if (idCampania.HasValue && idCampania.Value > 0)
            {
                idClienteExclusivo = await MarcaAsesorResolucion.ObtenerIdClienteExclusivoCampaniaAsync(
                    _unitOfWork, licenciaId.Value, idCampania.Value);
            }

            return await MarcaAsesorResolucion.ResolverMarcaEfectivaAsync(
                _unitOfWork, licencia, idClienteExclusivo);
        }

    }
}

