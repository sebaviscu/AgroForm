using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Configuracion;
using AgroForm.Business.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using System.Security.Claims;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Services
{
    public class ActividadService : IActividadService
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ILogger<ActividadService> _logger;
        private readonly IUserContext _userContext;
        private readonly AppDbContext _dbContext;
        private readonly IStockService _stockService;
        private readonly IDictionary<TipoActividadEnum, object> _reposPorTipo;
        private readonly IDictionary<Type, object> _reposPorTipoClr;

        public ActividadService(ILogger<ActividadService> logger, IUserContext userContext, IUnitOfWork unitOfWork, AppDbContext dbContext, IStockService stockService)
        {
            _unitOfWork = unitOfWork;
            _logger = logger;
            _userContext = userContext;
            _dbContext = dbContext;
            _stockService = stockService;

            var repoAnalisis = unitOfWork.Repository<AnalisisSuelo>();
            var repoCosecha = unitOfWork.Repository<Cosecha>();
            var repoFert = unitOfWork.Repository<Fertilizacion>();
            var repoMonit = unitOfWork.Repository<Monitoreo>();
            var repoOtra = unitOfWork.Repository<OtraLabor>();
            var repoPulv = unitOfWork.Repository<Pulverizacion>();
            var repoRiego = unitOfWork.Repository<Riego>();
            var repoSiembra = unitOfWork.Repository<Siembra>();
            var repoAcopio = unitOfWork.Repository<Acopio>();

            _reposPorTipo = new Dictionary<TipoActividadEnum, object>
            {
                { TipoActividadEnum.AnalisisSuelo, repoAnalisis },
                { TipoActividadEnum.Cosecha, repoCosecha },
                { TipoActividadEnum.Fertilizado, repoFert },
                { TipoActividadEnum.Monitoreo, repoMonit },
                { TipoActividadEnum.OtrasLabores, repoOtra },
                { TipoActividadEnum.Pulverizacion, repoPulv },
                { TipoActividadEnum.Riego, repoRiego },
                { TipoActividadEnum.Siembra, repoSiembra },
                { TipoActividadEnum.Acopio, repoAcopio }
            };

            _reposPorTipoClr = new Dictionary<Type, object>
            {
                { typeof(AnalisisSuelo), repoAnalisis },
                { typeof(Cosecha), repoCosecha },
                { typeof(Fertilizacion), repoFert },
                { typeof(Monitoreo), repoMonit },
                { typeof(OtraLabor), repoOtra },
                { typeof(Pulverizacion), repoPulv },
                { typeof(Riego), repoRiego },
                { typeof(Siembra), repoSiembra },
                { typeof(Acopio), repoAcopio }
            };
        }

        [Obsolete("Este método será eliminado en una versión futura. Usar el nuevo GetLaboresByAsync que ejecuta el SP GetLaboresByAsync.")]
        public async Task<OperationResult<List<LaborDTO>>> GetLaboresByAsyncLegacy(int? idCampania = null, int? idLote = null, List<int> idsLotes = null)
        {
            var labores = new List<LaborDTO>();

            IQueryable<T> aplicarFiltros<T>(IQueryable<T> query) where T : class, ILabor
            {
                if (idCampania.HasValue)
                    query = query.Where(x => x.IdCampania == idCampania.Value);
                if (idLote.HasValue)
                    query = query.Where(x => x.IdLote == idLote.Value);
                if (idsLotes != null && idsLotes.Any())
                    query = query.Where(x => idsLotes.Contains(x.IdLote));
                return query.Include(_ => _.TipoActividad)
                            .Include(_ => _.Campania)
                            .Include(_ => _.Lote)
                                .ThenInclude(_ => _.Campo);
            }

            try
            {
                var repoSiembra = _reposPorTipo[TipoActividadEnum.Siembra] as IGenericRepository<Siembra>;
                var siembras = await aplicarFiltros(repoSiembra.Query())
                    .Select(s => new LaborDTO
                    {
                        Id = s.Id,
                        TipoActividad = s.TipoActividad.Nombre,
                        IdTipoActividad = s.TipoActividad.Id,
                        IconoTipoActividad = s.TipoActividad.Icono,
                        IconoColorTipoActividad = s.TipoActividad.ColorIcono,
                        Fecha = s.Fecha,
                        Responsable = s.RegistrationUser,
                        RegistrationDate = s.RegistrationDate,
                        Detalle = $"Cultivo: {s.Cultivo.Nombre}, Superficie: {s.Superficie}, Densidad: {s.Densidad}",
                        Costo = s.Costo,
                        CostoUSD = s.CostoUSD,
                        CostoARS = s.CostoARS,
                        IdCampania = s.IdCampania,
                        Campania = s.Campania.Nombre,
                        Observacion = s.Observacion,
                        IdLote = s.IdLote,
                        Lote = s.Lote.Nombre,
                        Campo = s.Lote.Campo.Nombre,
                        EsDolar = s.IdMoneda == (int)Monedas.DolarOficial
                    }).ToListAsync();
                labores.AddRange(siembras);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error cargando siembras");
            }

            try
            {
                var riegos = await aplicarFiltros((_reposPorTipo[TipoActividadEnum.Riego] as IGenericRepository<Riego>).Query()).Select(r => new LaborDTO
                {
                    Id = r.Id,
                    TipoActividad = r.TipoActividad.Nombre,
                    IdTipoActividad = r.TipoActividad.Id,
                    IconoTipoActividad = r.TipoActividad.Icono,
                    IconoColorTipoActividad = r.TipoActividad.ColorIcono,
                    Fecha = r.Fecha,
                    Responsable = r.RegistrationUser,
                    RegistrationDate = r.RegistrationDate,
                    Detalle = $"Horas: {r.HorasRiego}, Volumen: {r.VolumenAgua}",
                    Costo = r.Costo,
                    CostoUSD = r.CostoUSD,
                    CostoARS = r.CostoARS,
                    IdCampania = r.IdCampania,
                    Campania = r.Campania.Nombre,
                    Observacion = r.Observacion,
                    IdLote = r.IdLote,
                    Lote = r.Lote.Nombre,
                    Campo = r.Lote.Campo.Nombre,
                    EsDolar = r.IdMoneda == (int)Monedas.DolarOficial
                }).ToListAsync();
                labores.AddRange(riegos);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error cargando riegos");
            }

            try
            {
                var fertilizaciones = await aplicarFiltros((_reposPorTipo[TipoActividadEnum.Fertilizado] as IGenericRepository<Fertilizacion>).Query()).Select(f => new LaborDTO
                {
                    Id = f.Id,
                    IdTipoActividad = f.TipoActividad.Id,
                    TipoActividad = f.TipoActividad.Nombre,
                    IconoTipoActividad = f.TipoActividad.Icono,
                    IconoColorTipoActividad = f.TipoActividad.ColorIcono,
                    Fecha = f.Fecha,
                    Responsable = f.RegistrationUser,
                    RegistrationDate = f.RegistrationDate,
                    Detalle = $"Nutriente: {f.Nutriente.Nombre}, Dosis: {f.Dosis}",
                    Costo = f.Costo,
                    CostoUSD = f.CostoUSD,
                    CostoARS = f.CostoARS,
                    IdCampania = f.IdCampania,
                    Campania = f.Campania.Nombre,
                    Observacion = f.Observacion,
                    IdLote = f.IdLote,
                    Lote = f.Lote.Nombre,
                    Campo = f.Lote.Campo.Nombre,
                    EsDolar = f.IdMoneda == (int)Monedas.DolarOficial
                }).ToListAsync();
                labores.AddRange(fertilizaciones);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error cargando fertilizaciones");
            }

            try
            {
                var pulverizaciones = await aplicarFiltros((_reposPorTipo[TipoActividadEnum.Pulverizacion] as IGenericRepository<Pulverizacion>).Query()).Select(p => new LaborDTO
                {
                    Id = p.Id,
                    IdTipoActividad = p.TipoActividad.Id,
                    TipoActividad = p.TipoActividad.Nombre,
                    IconoTipoActividad = p.TipoActividad.Icono,
                    IconoColorTipoActividad = p.TipoActividad.ColorIcono,
                    Fecha = p.Fecha,
                    RegistrationDate = p.RegistrationDate,
                    Responsable = p.RegistrationUser,
                    Detalle = $"Producto: {p.ProductoAgroquimico.Nombre}" +
                      $"{(p.Volumen.HasValue ? $", Volumen: {p.Volumen:N1}" : "")}" +
                      $"{(p.Dosis.HasValue ? $", Dosis: {p.Dosis:N1}" : "")}" +
                      $"{(string.IsNullOrEmpty(p.CondicionesClimaticas) ? "" : $", Cond: {p.CondicionesClimaticas}")}",
                    Costo = p.Costo,
                    CostoUSD = p.CostoUSD,
                    CostoARS = p.CostoARS,
                    IdCampania = p.IdCampania,
                    Campania = p.Campania.Nombre,
                    Observacion = p.Observacion,
                    IdLote = p.IdLote,
                    Lote = p.Lote.Nombre,
                    Campo = p.Lote.Campo.Nombre,
                    EsDolar = p.IdMoneda == (int)Monedas.DolarOficial
                }).ToListAsync();
                labores.AddRange(pulverizaciones);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error cargando pulverizaciones");
            }

            try
            {
                var monitoreos = await aplicarFiltros((_reposPorTipo[TipoActividadEnum.Monitoreo] as IGenericRepository<Monitoreo>).Query()).Select(m => new LaborDTO
                {
                    Id = m.Id,
                    IdTipoActividad = m.TipoActividad.Id,
                    TipoActividad = m.TipoActividad.Nombre,
                    IconoTipoActividad = m.TipoActividad.Icono,
                    IconoColorTipoActividad = m.TipoActividad.ColorIcono,
                    Fecha = m.Fecha,
                    Responsable = m.RegistrationUser,
                    RegistrationDate = m.RegistrationDate,
                    Detalle = $"{m.TipoMonitoreo.Tipo}: {m.TipoMonitoreo.Nombre}",
                    Costo = m.Costo,
                    CostoUSD = m.CostoUSD,
                    CostoARS = m.CostoARS,
                    IdCampania = m.IdCampania,
                    Campania = m.Campania.Nombre,
                    Observacion = m.Observacion,
                    IdLote = m.IdLote,
                    Lote = m.Lote.Nombre,
                    Campo = m.Lote.Campo.Nombre,
                    EsDolar = m.IdMoneda == (int)Monedas.DolarOficial
                }).ToListAsync();
                labores.AddRange(monitoreos);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error cargando monitoreos");
            }

            try
            {
                var cosechas = await aplicarFiltros((_reposPorTipo[TipoActividadEnum.Cosecha] as IGenericRepository<Cosecha>).Query()).Select(c => new LaborDTO
                {
                    Id = c.Id,
                    IdTipoActividad = c.TipoActividad.Id,
                    TipoActividad = c.TipoActividad.Nombre,
                    IconoTipoActividad = c.TipoActividad.Icono,
                    IconoColorTipoActividad = c.TipoActividad.ColorIcono,
                    Fecha = c.Fecha,
                    Responsable = c.RegistrationUser,
                    RegistrationDate = c.RegistrationDate,
                    Detalle = $"Cultivo: {c.Cultivo.Nombre}" +
                      $"{(c.Rendimiento.HasValue ? $", Rendimiento: {c.Rendimiento:N1}" : "")}" +
                      $"{(c.HumedadGrano.HasValue ? $", Humedad: {c.HumedadGrano:N1}%" : "")}" +
                      $"{(c.SuperficieCosechada.HasValue ? $", Sup: {c.SuperficieCosechada:N1}" : "")}",
                    Costo = c.Costo,
                    CostoUSD = c.CostoUSD,
                    CostoARS = c.CostoARS,
                    IdCampania = c.IdCampania,
                    Campania = c.Campania.Nombre,
                    Observacion = c.Observacion,
                    IdLote = c.IdLote,
                    Lote = c.Lote.Nombre,
                    Campo = c.Lote.Campo.Nombre,
                    EsDolar = c.IdMoneda == (int)Monedas.DolarOficial
                }).ToListAsync();
                labores.AddRange(cosechas);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error cargando cosechas");
            }

            try
            {
                var analisis = await aplicarFiltros((_reposPorTipo[TipoActividadEnum.AnalisisSuelo] as IGenericRepository<AnalisisSuelo>).Query()).Select(a => new LaborDTO
                {
                    Id = a.Id,
                    IdTipoActividad = a.TipoActividad.Id,
                    TipoActividad = a.TipoActividad.Nombre,
                    IconoTipoActividad = a.TipoActividad.Icono,
                    IconoColorTipoActividad = a.TipoActividad.ColorIcono,
                    Fecha = a.Fecha,
                    Costo = a.Costo,
                    CostoUSD = a.CostoUSD,
                    CostoARS = a.CostoARS,
                    Responsable = a.RegistrationUser,
                    RegistrationDate = a.RegistrationDate,
                    Detalle = (a.PH.HasValue || a.MateriaOrganica.HasValue || a.Nitrogeno.HasValue || a.Fosforo.HasValue || a.Potasio.HasValue || a.ConductividadElectrica.HasValue || a.CIC.HasValue || !string.IsNullOrEmpty(a.Textura))
                        ? $"{(a.PH.HasValue ? $"pH: {a.PH:N1}, " : "")}" +
                          $"{(a.MateriaOrganica.HasValue ? $"MO: {a.MateriaOrganica:N1}%, " : "")}" +
                          $"{(a.Nitrogeno.HasValue ? $"N: {a.Nitrogeno:N1}, " : "")}" +
                          $"{(a.Fosforo.HasValue ? $"P: {a.Fosforo:N1}, " : "")}" +
                          $"{(a.Potasio.HasValue ? $"K: {a.Potasio:N1}, " : "")}" +
                          $"{(a.ConductividadElectrica.HasValue ? $"CE: {a.ConductividadElectrica:N1}, " : "")}" +
                          $"{(a.CIC.HasValue ? $"CIC: {a.CIC:N1}, " : "")}" +
                          $"{(string.IsNullOrEmpty(a.Textura) ? "" : $"Textura: {a.Textura}")}"
                            .TrimEnd(',', ' ')
                        : string.Empty,
                    IdCampania = a.IdCampania,
                    Campania = a.Campania.Nombre,
                    Observacion = a.Observacion,
                    IdLote = a.IdLote,
                    Lote = a.Lote.Nombre,
                    Campo = a.Lote.Campo.Nombre,
                    EsDolar = a.IdMoneda == (int)Monedas.DolarOficial
                }).ToListAsync();
                labores.AddRange(analisis);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error cargando analisis");
            }

            try
            {
                var otras = await aplicarFiltros((_reposPorTipo[TipoActividadEnum.OtrasLabores] as IGenericRepository<OtraLabor>).Query()).Select(o => new LaborDTO
                {
                    Id = o.Id,
                    IdTipoActividad = o.TipoActividad.Id,
                    TipoActividad = o.TipoActividad.Nombre,
                    IconoTipoActividad = o.TipoActividad.Icono,
                    IconoColorTipoActividad = o.TipoActividad.ColorIcono,
                    Fecha = o.Fecha,
                    Responsable = o.RegistrationUser,
                    RegistrationDate = o.RegistrationDate,
                    Detalle = $"Descripción: {o.Observacion}",
                    Costo = o.Costo,
                    CostoUSD = o.CostoUSD,
                    CostoARS = o.CostoARS,
                    IdCampania = o.IdCampania,
                    Campania = o.Campania.Nombre,
                    Observacion = o.Observacion,
                    IdLote = o.IdLote,
                    Lote = o.Lote.Nombre,
                    Campo = o.Lote.Campo.Nombre,
                    EsDolar = o.IdMoneda == (int)Monedas.DolarOficial
                }).ToListAsync();
                labores.AddRange(otras);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error cargando otras labores");
            }

            try
            {
                var acopios = await aplicarFiltros((_reposPorTipo[TipoActividadEnum.Acopio] as IGenericRepository<Acopio>).Query()).Select(a => new LaborDTO
                {
                    Id = a.Id,
                    IdTipoActividad = a.TipoActividad.Id,
                    TipoActividad = a.TipoActividad.Nombre,
                    IconoTipoActividad = a.TipoActividad.Icono,
                    IconoColorTipoActividad = a.TipoActividad.ColorIcono,
                    Fecha = a.Fecha,
                    Responsable = a.RegistrationUser,
                    RegistrationDate = a.RegistrationDate,
                    Detalle = $"Código: {a.Codigo}, Capacidad: {a.CapacidadTotalTn}tn, Humedad: {a.HumedadGrano}%",
                    Costo = a.Costo,
                    CostoUSD = a.CostoUSD,
                    CostoARS = a.CostoARS,
                    IdCampania = a.IdCampania,
                    Campania = a.Campania.Nombre,
                    Observacion = a.Observacion,
                    IdLote = a.IdLote,
                    Lote = a.Lote.Nombre,
                    Campo = a.Lote.Campo.Nombre,
                    EsDolar = a.IdMoneda == (int)Monedas.DolarOficial
                }).ToListAsync();
                labores.AddRange(acopios);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error cargando acopios");
            }

            return OperationResult<List<LaborDTO>>.SuccessResult(labores.OrderByDescending(l => l.RegistrationDate).ToList());
        }

        public async Task<OperationResult<List<LaborDTO>>> GetLaboresByAsync(int? idCampania = null, int? idLote = null, List<int> idsLotes = null)
        {
            try
            {
                // Si no se especifica campaña, usar la del usuario actual
                if (!idCampania.HasValue)
                {
                    idCampania = _userContext.IdCampaña;
                }

                // Si no hay campaña activa, devolver lista vacía
                if (!idCampania.HasValue)
                {
                    _logger.LogInformation("No hay campaña activa, devolviendo lista vacía de labores");
                    return OperationResult<List<LaborDTO>>.SuccessResult(new List<LaborDTO>());
                }

                var idLicencia = _userContext.IdLicencia ?? 0;
                var idsLotesStr = idsLotes != null && idsLotes.Any() ? string.Join(",", idsLotes) : null;

                _logger.LogInformation("Ejecutando SP GetLaboresByAsync: IdLicencia={IdLicencia}, IdCampania={IdCampania}, IdLote={IdLote}, IdsLotes={IdsLotes}",
                    idLicencia, idCampania, idLote, idsLotesStr);

                var labores = await _dbContext.Database
                    .SqlQueryRaw<LaborDTO>(
                        "EXEC GetLaboresByAsync @p0, @p1, @p2, @p3",
                        idLicencia,
                        idCampania,
                        idLote,
                        idsLotesStr)
                    .ToListAsync();

                return OperationResult<List<LaborDTO>>.SuccessResult(labores);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al cargar labores mediante SP GetLaboresByAsync");
                return OperationResult<List<LaborDTO>>.Failure(
                    "Ocurrió un problema al obtener las labores.", "DATABASE_ERROR");
            }
        }

        /// <summary>
        /// Valida que todas las referencias de la labor existan dentro de la
        /// licencia activa (o sean globales, cuando la entidad lo permite).
        /// </summary>
        private async Task<string?> ValidarReferenciasLaborAsync(ILabor actividad)
        {
            if (!await ExisteEnLicenciaAsync<Lote>(actividad.IdLote))
                return "El lote no existe o no pertenece a su licencia.";

            if (!await ExisteEnLicenciaAsync<Campania>(actividad.IdCampania))
                return "La campaña no existe o no pertenece a su licencia.";

            var idCiclo = (int?)actividad.GetType().GetProperty("IdCicloCultivo")?.GetValue(actividad);
            if (!await ExisteEnLicenciaAsync<CicloCultivo>(idCiclo))
                return "El ciclo de cultivo no existe o no pertenece a su licencia.";

            switch (actividad)
            {
                case Siembra siembra:
                    if (!await ExisteEnLicenciaAsync<Cultivo>(siembra.IdCultivo))
                        return "El cultivo no existe o no pertenece a su licencia.";
                    if (!await ExisteEnLicenciaAsync<Catalogo>(siembra.IdMetodoSiembra))
                        return "El método de siembra no existe o no pertenece a su licencia.";
                    break;

                case Cosecha cosecha:
                    if (!await ExisteEnLicenciaAsync<Cultivo>(cosecha.IdCultivo))
                        return "El cultivo no existe o no pertenece a su licencia.";
                    break;

                case Acopio acopio:
                    if (!await ExisteEnLicenciaAsync<Cultivo>(acopio.IdCultivo))
                        return "El cultivo no existe o no pertenece a su licencia.";
                    break;

                case Fertilizacion fertilizacion:
                    if (!await ExisteEnLicenciaAsync<Catalogo>(fertilizacion.IdNutriente))
                        return "El nutriente no existe o no pertenece a su licencia.";
                    if (!await ExisteEnLicenciaAsync<Catalogo>(fertilizacion.IdTipoFertilizante))
                        return "El tipo de fertilizante no existe o no pertenece a su licencia.";
                    if (!await ExisteEnLicenciaAsync<Catalogo>(fertilizacion.IdMetodoAplicacion))
                        return "El método de aplicación no existe o no pertenece a su licencia.";
                    break;

                case Pulverizacion pulverizacion:
                    if (!await ExisteEnLicenciaAsync<Catalogo>(pulverizacion.IdProductoAgroquimico))
                        return "El producto agroquímico no existe o no pertenece a su licencia.";
                    break;

                case Monitoreo monitoreo:
                    if (!await ExisteEnLicenciaAsync<Catalogo>(monitoreo.IdTipoMonitoreo))
                        return "El tipo de monitoreo no existe o no pertenece a su licencia.";
                    if (!await ExisteEnLicenciaAsync<EstadoFenologico>(monitoreo.IdEstadoFenologico))
                        return "El estado fenológico no existe o no pertenece a su licencia.";
                    break;

                case Riego riego:
                    if (!await ExisteEnLicenciaAsync<Catalogo>(riego.IdMetodoRiego))
                        return "El método de riego no existe o no pertenece a su licencia.";
                    if (!await ExisteEnLicenciaAsync<Catalogo>(riego.IdFuenteAgua))
                        return "La fuente de agua no existe o no pertenece a su licencia.";
                    break;

                case AnalisisSuelo analisis:
                    if (!await ExisteEnLicenciaAsync<Catalogo>(analisis.IdLaboratorio))
                        return "El laboratorio no existe o no pertenece a su licencia.";
                    break;
            }

            var validacionConsumo = await _stockService.ValidarConsumoLaborAsync(actividad);
            if (!validacionConsumo.Success)
                return validacionConsumo.ErrorMessage;

            return null;
        }

        private async Task<bool> ExisteEnLicenciaAsync<T>(int? id) where T : class
        {
            if (!id.HasValue || id.Value <= 0)
                return true;

            return await _unitOfWork.Repository<T>()
                .Query()
                .AnyAsync(e => EF.Property<int>(e, nameof(EntityBase.Id)) == id.Value);
        }

        public async Task<OperationResult<bool>> SaveActividadAsync(List<ILabor> actividades)
        {
            try
            {
                return await EfTransactionHelper.ExecuteAsync<bool>(_dbContext, async () =>
                {
                    foreach (var actividad in actividades)
                    {
                        // Un reintento de la execution strategy debe reinsertar
                        // las entidades nuevas, no reutilizar el Id del intento
                        // anterior que fue revertido. También se desprenden las
                        // navegaciones que EF pudo fijar en el intento previo.
                        actividad.Id = 0;
                        LimpiarNavegacionesDeEntidad(actividad);
                    }

                    foreach (var actividad in actividades)
                    {
                        var errorReferencia = await ValidarReferenciasLaborAsync(actividad);
                        if (errorReferencia != null)
                        {
                            return OperationResult<bool>.Failure(errorReferencia, "VALIDATION_ERROR");
                        }

                        var tipoClr = actividad.GetType();
                        if (!_reposPorTipoClr.TryGetValue(tipoClr, out var repoObj))
                        {
                            _logger.LogWarning("No existe repositorio para el tipo CLR {Tipo}", tipoClr.Name);
                            continue;
                        }

                        dynamic repo = repoObj;
                        await repo.AddAsync((dynamic)actividad);
                    }

                    await _unitOfWork.SaveAsync();

                    foreach (var actividad in actividades)
                    {
                        var sincronizacion = await _stockService.SincronizarConsumoLaborAsync(actividad);
                        if (!sincronizacion.Success)
                        {
                            return OperationResult<bool>.Failure(
                                sincronizacion.ErrorMessage, sincronizacion.ErrorCode);
                        }
                    }

                    await _unitOfWork.SaveAsync();
                    return OperationResult<bool>.SuccessResult(true);
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error guardando actividades");
                return OperationResult<bool>.Failure(
                    "Ocurrió un problema al guardar la actividad.", "DATABASE_ERROR");
            }
        }

        public async Task<object> GetLaboresByAsync(int idActividad, TipoActividadEnum idTipoActividad)
        {
            if (!_reposPorTipo.TryGetValue(idTipoActividad, out var repoObj))
                return null;

            try
            {
                switch (idTipoActividad)
                {
                    case TipoActividadEnum.Siembra:
                        var repoSembra = repoObj as IGenericRepository<Siembra>;
                        return await repoSembra.Query()
                            .Include(s => s.TipoActividad)
                            .Include(s => s.Cultivo)
                            .Include(s => s.MetodoSiembra)
                            .Include(s => s.Moneda)
                            .Include(s => s.Lote)
                                .ThenInclude(l => l.Campo)
                            .FirstOrDefaultAsync(s => s.Id == idActividad);

                    case TipoActividadEnum.Riego:
                        var repoRiego = repoObj as IGenericRepository<Riego>;
                        return await repoRiego.Query()
                            .Include(s => s.Moneda)
                            .Include(r => r.TipoActividad)
                            .Include(r => r.MetodoRiego)
                            .Include(r => r.FuenteAgua)
                            .Include(r => r.UnidadVolumenAgua)
                            .Include(r => r.Lote)
                                .ThenInclude(l => l.Campo)
                            .FirstOrDefaultAsync(r => r.Id == idActividad);

                    case TipoActividadEnum.Fertilizado:
                        var repoFertilizacion = repoObj as IGenericRepository<Fertilizacion>;
                        return await repoFertilizacion.Query()
                            .Include(s => s.Moneda)
                            .Include(f => f.TipoActividad)
                            .Include(f => f.Nutriente)
                            .Include(f => f.TipoFertilizante)
                            .Include(f => f.MetodoAplicacion)
                            .Include(f => f.UnidadCantidad)
                            .Include(f => f.UnidadDosis)
                            .Include(f => f.Lote)
                                .ThenInclude(l => l.Campo)
                            .FirstOrDefaultAsync(f => f.Id == idActividad);

                    case TipoActividadEnum.Pulverizacion:
                        var repoPulverizacion = repoObj as IGenericRepository<Pulverizacion>;
                        return await repoPulverizacion.Query()
                            .Include(s => s.Moneda)
                            .Include(p => p.TipoActividad)
                            .Include(p => p.ProductoAgroquimico)
                            .Include(p => p.UnidadVolumen)
                            .Include(p => p.UnidadDosis)
                            .Include(p => p.Lote)
                                .ThenInclude(l => l.Campo)
                            .FirstOrDefaultAsync(p => p.Id == idActividad);

                    case TipoActividadEnum.Monitoreo:
                        var repoMonitoreo = repoObj as IGenericRepository<Monitoreo>;
                        return await repoMonitoreo.Query()
                            .Include(s => s.Moneda)
                            .Include(m => m.TipoActividad)
                            .Include(m => m.TipoMonitoreo)
                            .Include(m => m.EstadoFenologico)
                            .Include(m => m.Lote)
                                .ThenInclude(l => l.Campo)
                            .FirstOrDefaultAsync(m => m.Id == idActividad);

                    case TipoActividadEnum.Cosecha:
                        var repoCosecha = repoObj as IGenericRepository<Cosecha>;
                        return await repoCosecha.Query()
                            .Include(s => s.Moneda)
                            .Include(c => c.TipoActividad)
                            .Include(c => c.Cultivo)
                            .Include(c => c.UnidadRendimiento)
                            .Include(c => c.UnidadSuperficieCosechada)
                            .Include(c => c.Lote)
                                .ThenInclude(l => l.Campo)
                            .FirstOrDefaultAsync(c => c.Id == idActividad);

                    case TipoActividadEnum.AnalisisSuelo:
                        var repoAnalisis = repoObj as IGenericRepository<AnalisisSuelo>;
                        return await repoAnalisis.Query()
                            .Include(s => s.Moneda)
                            .Include(a => a.TipoActividad)
                            .Include(a => a.Laboratorio)
                            .Include(a => a.Lote)
                                .ThenInclude(l => l.Campo)
                            .FirstOrDefaultAsync(a => a.Id == idActividad);

                    case TipoActividadEnum.OtrasLabores:
                        var repoOtra = repoObj as IGenericRepository<OtraLabor>;
                        return await repoOtra.Query()
                            .Include(s => s.Moneda)
                            .Include(o => o.TipoActividad)
                            .Include(o => o.Lote)
                                .ThenInclude(l => l.Campo)
                            .FirstOrDefaultAsync(o => o.Id == idActividad);

                    case TipoActividadEnum.Acopio:
                        var repoAcopio = repoObj as IGenericRepository<Acopio>;
                        return await repoAcopio.Query()
                            .Include(s => s.Moneda)
                            .Include(a => a.TipoActividad)
                            .Include(a => a.Lote)
                                .ThenInclude(l => l.Campo)
                            .FirstOrDefaultAsync(a => a.Id == idActividad);

                    default:
                        return null;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener la entidad con ID {IdActividad}", idActividad);
                return null;
            }
        }

        public async Task DeteleActividadAsync(int idActividad, TipoActividadEnum idTipoActividad)
        {
            await EliminarActividadAsync(idActividad, idTipoActividad);
        }

        public async Task<OperationResult> EliminarActividadAsync(int idActividad, TipoActividadEnum idTipoActividad)
        {
            if (!_reposPorTipo.TryGetValue(idTipoActividad, out var repoObj))
                return OperationResult.Failure("El tipo de actividad no es válido.", "VALIDATION_ERROR");

            try
            {
                return await EfTransactionHelper.ExecuteAsync(_dbContext, async () =>
                {
                    dynamic repo = repoObj;
                    object? existente = await repo.GetByIdAsync(idActividad);
                    if (existente == null)
                    {
                        return OperationResult.Failure(
                            "La labor no existe o no pertenece a su licencia.", "NOT_FOUND");
                    }

                    var reversion = await _stockService.RevertirConsumoLaborAsync(idActividad, (int)idTipoActividad);
                    if (!reversion.Success)
                    {
                        return OperationResult.Failure(reversion.ErrorMessage, reversion.ErrorCode);
                    }

                    await repo.DeleteAsync((dynamic)existente);

                    var tipoAdjunto = TiposAdjuntoOperacion.DesdeTipoActividad(idTipoActividad);
                    if (tipoAdjunto != null)
                    {
                        var repoAdjuntos = _unitOfWork.Repository<AdjuntoOperacion>();
                        var adjuntos = await repoAdjuntos.Query()
                            .Where(a => a.TipoEntidad == tipoAdjunto && a.IdEntidad == idActividad)
                            .ToListAsync();
                        if (adjuntos.Count > 0)
                            await repoAdjuntos.DeleteRangeAsync(adjuntos);
                    }

                    await _unitOfWork.SaveAsync();
                    return OperationResult.SuccessResult();
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al borrar la entidad con ID {IdActividad}", idActividad);
                return OperationResult.Failure(
                    "Ocurrió un problema al eliminar la labor.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<ILabor>> UpdateActividadAsync(ILabor actividad)
        {
            try
            {
                if (actividad == null || actividad.Id <= 0)
                {
                    return OperationResult<ILabor>.Failure(
                        "La labor no existe o no pertenece a su licencia.",
                        "NOT_FOUND");
                }

                var tipoClr = actividad.GetType();
                if (!_reposPorTipoClr.TryGetValue(tipoClr, out var repoObj))
                {
                    return OperationResult<ILabor>.Failure($"Tipo de actividad no soportado: {tipoClr.Name}", "UNSUPPORTED_TYPE");
                }

                return await EfTransactionHelper.ExecuteAsync<ILabor>(_dbContext, async () =>
                {
                    // Cargar la fila real y validar la licencia antes de copiar.
                    // FindAsync puede saltar el query filter; la comparación
                    // explícita mantiene el aislamiento multi-licencia.
                    var existente = await _dbContext.FindAsync(tipoClr, new object[] { actividad.Id }) as ILabor;
                    var licenciaActual = _userContext.IdLicencia;

                    if (existente == null
                        || (!_userContext.IsSuperAdmin
                            && (!licenciaActual.HasValue || existente.IdLicencia != licenciaActual)))
                    {
                        return OperationResult<ILabor>.Failure(
                            "La labor no existe o no pertenece a su licencia.",
                            "NOT_FOUND");
                    }

                    var stockValidation = await _stockService.ValidarConsumoLaborAsync(actividad);
                    if (!stockValidation.Success)
                    {
                        return OperationResult<ILabor>.Failure(
                            stockValidation.ErrorMessage, stockValidation.ErrorCode);
                    }

                    CopiarPropiedadesEditables(existente, actividad);

                    var errorReferencia = await ValidarReferenciasLaborAsync(existente);
                    if (errorReferencia != null)
                    {
                        return OperationResult<ILabor>.Failure(errorReferencia, "VALIDATION_ERROR");
                    }

                    dynamic repo = repoObj;
                    if (!await repo.UpdateAsync((dynamic)existente))
                    {
                        return OperationResult<ILabor>.Failure(
                            "La labor no existe o no pertenece a su licencia.",
                            "NOT_FOUND");
                    }

                    var sincronizacion = await _stockService.SincronizarConsumoLaborAsync(existente);
                    if (!sincronizacion.Success)
                    {
                        return OperationResult<ILabor>.Failure(
                            sincronizacion.ErrorMessage, sincronizacion.ErrorCode);
                    }

                    await _unitOfWork.SaveAsync();
                    return OperationResult<ILabor>.SuccessResult(existente);
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error editar actividad tipo {Tipo}", actividad.GetType().Name);
                return OperationResult<ILabor>.Failure($"Ocurrió un problema al actualizar el registro.", "DATABASE_ERROR");
            }
        }

        private void LimpiarNavegacionesDeEntidad(object entidad)
        {
            var entityType = _dbContext.Model.FindEntityType(entidad.GetType())!;
            foreach (var navegacion in entityType.GetNavigations())
            {
                if (navegacion.IsCollection)
                    continue;

                entidad.GetType().GetProperty(navegacion.Name)!.SetValue(entidad, null);
            }
        }

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, System.Reflection.PropertyInfo[]> PropiedadesEditablesCache = new();

        /// <summary>
        /// Copia solo escalares editables. Excluye claves, tenant, campaña,
        /// tipo de actividad, usuario y auditoría, además de [NonUpdatable].
        /// </summary>
        private static void CopiarPropiedadesEditables(ILabor destino, ILabor origen)
        {
            var tipo = destino.GetType();
            if (tipo != origen.GetType())
                return;

            var propiedades = PropiedadesEditablesCache.GetOrAdd(tipo, t =>
                t.GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
                    .Where(p => p.CanRead && p.CanWrite)
                    .Where(p => !p.IsDefined(typeof(NonUpdatableAttribute), inherit: true))
                    .Where(p => p.PropertyType.IsValueType
                             || p.PropertyType == typeof(string)
                             || p.PropertyType == typeof(byte[]))
                    .Where(p => p.Name != nameof(ILabor.Id)
                             && p.Name != nameof(ILabor.IdLicencia)
                             && p.Name != nameof(ILabor.IdCampania)
                             && p.Name != nameof(ILabor.IdTipoActividad)
                             && p.Name != nameof(ILabor.IdUsuario)
                             && p.Name != nameof(ILabor.RegistrationDate)
                             && p.Name != nameof(ILabor.RegistrationUser)
                             && p.Name != nameof(ILabor.ModificationDate)
                             && p.Name != nameof(ILabor.ModificationUser))
                    .ToArray());

            foreach (var propiedad in propiedades)
            {
                var valor = propiedad.GetValue(origen);

                // El payload de edición offline puede omitir IdCicloCultivo
                // (queda el default 0): preservar el ciclo real de la labor.
                if (propiedad.Name == "IdCicloCultivo" && Convert.ToInt32(valor) <= 0)
                    continue;

                propiedad.SetValue(destino, valor);
            }
        }

        // El método UpdateEntityAsync ya no es necesario ya que UpdateActividadAsync usa los repositorios directamente.

        public async Task<OperationResult<List<Siembra>>> GetSiembrasAsync()
        {
            try
            {
                var repo = _reposPorTipoClr[typeof(Siembra)] as IGenericRepository<Siembra>;
                
                // Solo filtrar por campaña si el claim tiene un valor
                if (_userContext.IdCampaña.HasValue)
                {
                    var list = await repo.Query()
                        .Where(_ => _.IdCampania == _userContext.IdCampaña.Value)
                        .Include(_ => _.Cultivo)
                        .ToListAsync();

                    return OperationResult<List<Siembra>>.SuccessResult(list);
                }
                else
                {
                    // Si no hay campaña activa, devolver lista vacía
                    return OperationResult<List<Siembra>>.SuccessResult(new List<Siembra>());
                }
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Error al obtener siembras");
                return OperationResult<List<Siembra>>.Failure("No se pudieron obtener las siembras.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<List<Acopio>>> GetAcopiosAsync()
        {
            try
            {
                var repo = _reposPorTipoClr[typeof(Acopio)] as IGenericRepository<Acopio>;

                // Solo filtrar por campaña si el claim tiene un valor
                if (_userContext.IdCampaña.HasValue)
                {
                    var list = await repo.Query()
                        .Where(_ => _.IdCampania == _userContext.IdCampaña.Value)
                        .Include(_ => _.Cultivo)
                        .ToListAsync();

                    return OperationResult<List<Acopio>>.SuccessResult(list);
                }
                else
                {
                    // Si no hay campaña activa, devolver lista vacía
                    return OperationResult<List<Acopio>>.SuccessResult(new List<Acopio>());
                }
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Error al obtener acopios");
                return OperationResult<List<Acopio>>.Failure("No se pudieron obtener los acopios.", "DATABASE_ERROR");
            }
        }
    }
}
