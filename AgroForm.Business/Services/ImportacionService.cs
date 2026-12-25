using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Satelital;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System.Globalization;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Importación de campos y lotes desde CSV/TSV/XLSX y polígonos desde
    /// KML/GeoJSON. La vista previa valida sin guardar; la confirmación vuelve
    /// a parsear el archivo y crea los registros con los servicios de dominio
    /// (que aplican el write guard, la auditoría y el tenant de la sesión).
    /// </summary>
    public partial class ImportacionService : IImportacionService
    {
        public const int MaxBytesPorDefecto = 2 * 1024 * 1024;
        public const int MaxBytesAbsoluto = 10 * 1024 * 1024;
        public const int MaxFilasPorDefecto = 500;
        public const int MaxFilasAbsoluto = 5000;

        private const string EstadoValida = "Valida";
        private const string EstadoOmitida = "Omitida";
        private const string EstadoError = "Error";
        private const string EstadoCreada = "Creada";

        private const string PrefijoRecursoImportacion = "importacion:";

        // El semáforo por proceso vive en PlanLicenciaLock (fallback InMemory y
        // serialización local). La idempotencia multi-instancia se garantiza con
        // sp_getapplock sobre "importacion:{idLicencia}:{idCampania}" dentro de
        // la transacción de confirmación.
        internal static int ConfirmacionesActivas =>
            PlanLicenciaLock.ContarRecursosActivos(PrefijoRecursoImportacion);

        internal static int ReferenciasConfirmacion(string clave)
            => PlanLicenciaLock.ReferenciasRecurso(PrefijoRecursoImportacion + clave);

        private readonly IUnitOfWork _unitOfWork;
        private readonly ICampoService _campoService;
        private readonly ILoteService _loteService;
        private readonly IPlanLicenciaService _planLicenciaService;
        private readonly IUserContext _userContext;
        private readonly ILogger<ImportacionService> _logger;

        public int MaxBytes { get; }
        public int MaxFilas { get; }

        public ImportacionService(
            IUnitOfWork unitOfWork,
            ICampoService campoService,
            ILoteService loteService,
            IPlanLicenciaService planLicenciaService,
            IUserContext userContext,
            IConfiguration configuration,
            ILogger<ImportacionService> logger)
        {
            _unitOfWork = unitOfWork;
            _campoService = campoService;
            _loteService = loteService;
            _planLicenciaService = planLicenciaService;
            _userContext = userContext;
            _logger = logger;

            MaxBytes = LeerLimite(configuration["Importacion:MaxBytes"], MaxBytesPorDefecto, 1024, MaxBytesAbsoluto);
            MaxFilas = LeerLimite(configuration["Importacion:MaxFilas"], MaxFilasPorDefecto, 1, MaxFilasAbsoluto);
        }

        private static int LeerLimite(string? valor, int porDefecto, int minimo, int maximo)
        {
            if (!int.TryParse(valor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var numero)
                || numero < minimo
                || numero > maximo)
            {
                return porDefecto;
            }

            return numero;
        }

        public async Task<OperationResult<ImportacionPreviewDto>> PrevisualizarAsync(
            string nombreArchivo,
            byte[] contenido,
            string? campoPorDefecto = null,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var preparacion = await PrepararAsync(nombreArchivo, contenido, campoPorDefecto, cancellationToken);
                if (!preparacion.Success)
                {
                    return OperationResult<ImportacionPreviewDto>.Failure(
                        preparacion.ErrorMessage, preparacion.ErrorCode);
                }

                var resultado = preparacion.Data!;
                var filas = resultado.Resultado.Filas;

                var preview = new ImportacionPreviewDto
                {
                    Formato = resultado.Resultado.Formato,
                    TotalFilas = filas.Count,
                    FilasValidas = filas.Count(f => f.Estado == EstadoValida),
                    FilasOmitidas = filas.Count(f => f.Estado == EstadoOmitida),
                    FilasConError = filas.Count(f => f.Estado == EstadoError),
                    Filas = filas.Select(MapFila).ToList()
                };

                await AplicarProyeccionPlanAsync(preview, resultado);

                return OperationResult<ImportacionPreviewDto>.SuccessResult(preview);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al previsualizar la importación");
                return OperationResult<ImportacionPreviewDto>.Failure(
                    "No se pudo analizar el archivo.", "DATABASE_ERROR");
            }
        }

        /// <summary>
        /// Proyecta el uso de campos/lotes/superficie contra los límites del
        /// plan activo sin persistir ni bloquear la vista previa. La proyección
        /// replica la creación de ConfirmarAsync: las filas con lote suman su
        /// superficie y las filas sin lote sólo suman si son la primera fila
        /// válida que crea el campo nuevo (las siguientes quedan omitidas al
        /// confirmar). Si la consulta del plan falla, se degrada a una
        /// proyección sin límites para no romper la vista previa; la
        /// confirmación sigue validando el plan.
        /// </summary>
        private async Task AplicarProyeccionPlanAsync(
            ImportacionPreviewDto preview,
            PreparacionImportacion preparacion)
        {
            var (camposNuevos, lotesNuevos, hectareasNuevas) = CalcularNuevosImportacion(preparacion);
            var info = await ObtenerInfoPlanParaPreviewAsync();

            var camposActuales = info?.CamposActuales ?? 0;
            var lotesActuales = info?.LotesActuales ?? 0;
            var hectareasActuales = info?.HectareasActuales ?? 0m;
            // En PlanLicenciaDto los Max* valen 0 cuando la entidad no tiene
            // límite configurado (null en PlanLicencia); acá se expone null.
            var maxCampos = info != null && info.MaxCampos > 0 ? info.MaxCampos : (int?)null;
            var maxLotes = info != null && info.MaxLotes > 0 ? info.MaxLotes : (int?)null;
            var maxHectareas = info != null && info.MaxHectareas > 0 ? info.MaxHectareas : (decimal?)null;

            var uso = new UsoProyectadoImportacionDto
            {
                CamposActuales = camposActuales,
                CamposNuevos = camposNuevos,
                CamposProyectados = camposActuales + camposNuevos,
                MaxCampos = maxCampos,
                LotesActuales = lotesActuales,
                LotesNuevos = lotesNuevos,
                LotesProyectados = lotesActuales + lotesNuevos,
                MaxLotes = maxLotes,
                HectareasActuales = hectareasActuales,
                HectareasNuevas = hectareasNuevas,
                HectareasProyectadas = Math.Round(
                    hectareasActuales + hectareasNuevas, 2, MidpointRounding.AwayFromZero),
                MaxHectareas = maxHectareas,
                EsPlanGratuito = info?.EsPlanGratuito ?? false,
                PlanNombre = info?.PlanNombre
            };

            preview.PlanCodigo = info?.PlanCodigo;
            preview.UsoProyectado = uso;

            var excedidos = new List<string>();
            if (maxCampos.HasValue && uso.CamposProyectados > maxCampos.Value)
                excedidos.Add(
                    $"campos {uso.CamposProyectados.ToString(CultureInfo.InvariantCulture)}/{maxCampos.Value.ToString(CultureInfo.InvariantCulture)}");
            if (maxLotes.HasValue && uso.LotesProyectados > maxLotes.Value)
                excedidos.Add(
                    $"lotes {uso.LotesProyectados.ToString(CultureInfo.InvariantCulture)}/{maxLotes.Value.ToString(CultureInfo.InvariantCulture)}");
            if (maxHectareas.HasValue && uso.HectareasProyectadas > maxHectareas.Value)
                excedidos.Add(
                    $"superficie {FormatearHectareas(uso.HectareasProyectadas)}/{FormatearHectareas(maxHectareas.Value)} ha");

            preview.ExcedeLimites = excedidos.Count > 0;
            preview.AdvertenciaPlan = excedidos.Count == 0
                ? null
                : ConstruirAdvertenciaPlan(info!, excedidos);
        }

        private static (int CamposNuevos, int LotesNuevos, decimal HectareasNuevas) CalcularNuevosImportacion(
            PreparacionImportacion preparacion)
        {
            var camposNuevos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var lotesNuevos = 0;
            var hectareasNuevas = 0m;

            foreach (var fila in preparacion.Resultado.Filas)
            {
                if (fila.Estado != EstadoValida)
                    continue;

                var nombreCampo = fila.CampoNombre!.Trim();
                var nombreLote = fila.LoteNombre!.Trim();

                var campoCreadoAhora = !preparacion.CamposExistentes.ContainsKey(nombreCampo)
                    && camposNuevos.Add(nombreCampo);

                if (nombreLote.Length == 0)
                {
                    if (campoCreadoAhora)
                        hectareasNuevas += fila.SuperficieHectareas ?? 0m;
                    continue;
                }

                lotesNuevos++;
                hectareasNuevas += fila.SuperficieHectareas ?? 0m;
            }

            return (
                camposNuevos.Count,
                lotesNuevos,
                Math.Round(hectareasNuevas, 2, MidpointRounding.AwayFromZero));
        }

        private async Task<PlanLicenciaDto?> ObtenerInfoPlanParaPreviewAsync()
        {
            try
            {
                var info = await _planLicenciaService.ObtenerInfoPlanAsync();
                if (info.Success)
                    return info.Data;

                _logger.LogWarning(
                    "No se pudo obtener el plan para la vista previa de importación ({ErrorCode}): {ErrorMessage}",
                    info.ErrorCode,
                    info.ErrorMessage);
                return null;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo obtener el plan para la vista previa de importación");
                return null;
            }
        }

        private static string ConstruirAdvertenciaPlan(PlanLicenciaDto info, List<string> excedidos)
        {
            var nombrePlan = info.PlanNombre?.Trim();
            if (string.IsNullOrWhiteSpace(nombrePlan))
                nombrePlan = info.PlanCodigo?.Trim();
            if (string.IsNullOrWhiteSpace(nombrePlan))
                nombrePlan = "actual";

            return $"El archivo supera los límites de tu plan {nombrePlan}: {string.Join(", ", excedidos)}. " +
                   "Podés previsualizar, pero al confirmar las filas que excedan el plan serán rechazadas.";
        }

        private static string FormatearHectareas(decimal valor)
            => valor.ToString("0.##", CultureInfo.GetCultureInfo("es-AR"));

        public async Task<OperationResult<ImportacionResumenDto>> ConfirmarAsync(
            string nombreArchivo,
            byte[] contenido,
            string? campoPorDefecto = null,
            CancellationToken cancellationToken = default)
        {
            try
            {
                if (!_userContext.IdLicencia.HasValue)
                {
                    return OperationResult<ImportacionResumenDto>.Failure(
                        "No hay una licencia activa para importar.", "NO_LICENSE");
                }

                var idCampania = _userContext.IdCampaña;
                if (!idCampania.HasValue)
                {
                    return OperationResult<ImportacionResumenDto>.Failure(
                        "No hay una campaña activa para importar.", "NO_CAMPAIGN");
                }

                var claveLock = $"{_userContext.IdLicencia.Value}:{idCampania.Value}";
                await using var bloqueo = await PlanLicenciaLock.AdquirirRecursoAsync(
                    _unitOfWork, PrefijoRecursoImportacion + claveLock, cancellationToken);
                return await bloqueo.EjecutarAsync(
                    () => ConfirmarBloqueadoAsync(
                        nombreArchivo, contenido, campoPorDefecto, cancellationToken),
                    cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al confirmar la importación");
                return OperationResult<ImportacionResumenDto>.Failure(
                    "No se pudo importar el archivo.", "DATABASE_ERROR");
            }
        }

        private async Task<OperationResult<ImportacionResumenDto>> ConfirmarBloqueadoAsync(
            string nombreArchivo,
            byte[] contenido,
            string? campoPorDefecto,
            CancellationToken cancellationToken)
        {
            var preparacion = await PrepararAsync(nombreArchivo, contenido, campoPorDefecto, cancellationToken);
            if (!preparacion.Success)
            {
                return OperationResult<ImportacionResumenDto>.Failure(
                    preparacion.ErrorMessage, preparacion.ErrorCode);
            }

            var preparado = preparacion.Data!;
            var filas = preparado.Resultado.Filas;
            var resumen = new ImportacionResumenDto
            {
                Formato = preparado.Resultado.Formato,
                TotalFilas = filas.Count
            };

            var camposCreadosEnImportacion = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (var fila in filas)
            {
                var dto = MapFila(fila);
                resumen.Filas.Add(dto);

                if (fila.Estado == EstadoError)
                {
                    resumen.Errores++;
                    continue;
                }

                if (fila.Estado == EstadoOmitida)
                {
                    resumen.Omitidos++;
                    continue;
                }

                int? campoCreadoEnFila = null;
                int? loteCreadoEnFila = null;
                Campo? campoCreado = null;
                Lote? loteCreado = null;
                LoteGeometria? geometriaCreada = null;

                try
                {
                    var nombreCampo = fila.CampoNombre!;
                    var nombreLote = fila.LoteNombre!;

                    var existeCampo = preparado.CamposExistentes.TryGetValue(nombreCampo, out var idCampo);
                    var campoCreadoAhora = false;

                    if (!existeCampo && !camposCreadosEnImportacion.TryGetValue(nombreCampo, out idCampo))
                    {
                        var nuevoCampo = new Campo
                        {
                            Nombre = nombreCampo,
                            Ubicacion = fila.Ubicacion,
                            SuperficieHectareas = nombreLote.Length == 0 ? fila.SuperficieHectareas : null,
                            Latitud = fila.Latitud!.Value,
                            Longitud = fila.Longitud!.Value,
                            CoordenadasPoligono = fila.Poligono?.CoordenadasCampoJson
                        };
                        campoCreado = nuevoCampo;

                        var resultadoCampo = await _campoService.CreateAsync(nuevoCampo);
                        if (!resultadoCampo.Success)
                        {
                            dto.Estado = EstadoError;
                            dto.Mensaje = resultadoCampo.ErrorMessage;
                            resumen.Errores++;
                            continue;
                        }

                        idCampo = resultadoCampo.Data.Id;
                        campoCreadoAhora = true;
                        campoCreadoEnFila = idCampo;
                    }

                    dto.CampoId = idCampo;

                    if (nombreLote.Length == 0)
                    {
                        if (campoCreadoAhora)
                        {
                            camposCreadosEnImportacion[nombreCampo] = idCampo;
                            resumen.CamposCreados++;
                            dto.Estado = EstadoCreada;
                            dto.Mensaje = "Campo creado.";
                        }
                        else
                        {
                            dto.Estado = EstadoOmitida;
                            dto.Mensaje = "El campo ya fue creado en esta importación.";
                            resumen.Omitidos++;
                        }
                        continue;
                    }

                    var nuevoLote = new Lote
                    {
                        Nombre = nombreLote,
                        SuperficieHectareas = fila.SuperficieHectareas,
                        IdCampo = idCampo
                    };
                    loteCreado = nuevoLote;

                    var resultadoLote = await _loteService.CreateAsync(nuevoLote);
                    if (!resultadoLote.Success)
                    {
                        DesprenderEntidad(campoCreado);
                        DesprenderEntidad(loteCreado);
                        var compensada = await CompensarFilaAsync(campoCreadoEnFila, null);
                        if (!compensada)
                        {
                            throw new InvalidOperationException(
                                $"No se pudo compensar la importación de la fila {fila.NumeroFila}.");
                        }

                        dto.Estado = EstadoError;
                        dto.Mensaje = resultadoLote.ErrorMessage;
                        dto.CampoId = null;
                        dto.LoteId = null;
                        resumen.Errores++;
                        continue;
                    }

                    loteCreadoEnFila = resultadoLote.Data.Id;
                    dto.LoteId = loteCreadoEnFila;

                    if (fila.Poligono != null)
                    {
                        geometriaCreada = new LoteGeometria
                        {
                            IdLote = loteCreadoEnFila.Value,
                            GeometriaOriginal = fila.Poligono.GeoJson,
                            GeometriaSimplificada = fila.Poligono.GeoJson,
                            AreaHa = fila.Poligono.AreaHa,
                            CentroLat = (decimal)fila.Poligono.CentroLat,
                            CentroLng = (decimal)fila.Poligono.CentroLng,
                            BoundsJson = fila.Poligono.BoundsJson,
                            FechaCalculo = TimeHelper.GetArgentinaTime()
                        };

                        await _unitOfWork.Repository<LoteGeometria>().AddAsync(geometriaCreada);
                        await _unitOfWork.SaveAsync();
                    }

                    if (campoCreadoAhora)
                    {
                        camposCreadosEnImportacion[nombreCampo] = idCampo;
                        resumen.CamposCreados++;
                    }
                    resumen.LotesCreados++;

                    dto.Estado = EstadoCreada;
                    dto.Mensaje = fila.Poligono != null
                        ? "Lote creado con geometría."
                        : "Lote creado.";
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Error al importar la fila {NumeroFila}", fila.NumeroFila);
                    DesprenderEntidad(campoCreado);
                    DesprenderEntidad(loteCreado);
                    DesprenderEntidad(geometriaCreada);
                    await CompensarFilaAsync(campoCreadoEnFila, loteCreadoEnFila);
                    throw;
                }
                finally
                {
                    DesprenderEntidad(campoCreado);
                    DesprenderEntidad(loteCreado);
                    DesprenderEntidad(geometriaCreada);
                }
            }

            return OperationResult<ImportacionResumenDto>.SuccessResult(resumen);
        }

        private async Task<bool> CompensarFilaAsync(int? idCampo, int? idLote)
        {
            var entidadesEliminadas = new List<object>();

            try
            {
                var huboCambios = false;

                if (idLote.HasValue)
                {
                    var lote = await _unitOfWork.Repository<Lote>().Query()
                        .FirstOrDefaultAsync(l => l.Id == idLote.Value);

                    if (lote != null)
                    {
                        await _unitOfWork.Repository<Lote>().DeleteAsync(lote);
                        entidadesEliminadas.Add(lote);
                        huboCambios = true;
                    }
                }

                if (idCampo.HasValue)
                {
                    var campo = await _unitOfWork.Repository<Campo>().Query()
                        .FirstOrDefaultAsync(c => c.Id == idCampo.Value);

                    if (campo != null)
                    {
                        await _unitOfWork.Repository<Campo>().DeleteAsync(campo);
                        entidadesEliminadas.Add(campo);
                        huboCambios = true;
                    }
                }

                if (huboCambios)
                    await _unitOfWork.SaveAsync();

                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al compensar la importación de una fila");
                return false;
            }
            finally
            {
                foreach (var entidad in entidadesEliminadas)
                    DesprenderEntidad(entidad);
            }
        }

        private void DesprenderEntidad(object? entidad)
        {
            if (entidad == null)
                return;

            var entry = _unitOfWork.Context.Entry(entidad);
            if (entry.State != EntityState.Detached)
                entry.State = EntityState.Detached;
        }

        private async Task<OperationResult<PreparacionImportacion>> PrepararAsync(
            string nombreArchivo,
            byte[] contenido,
            string? campoPorDefecto,
            CancellationToken cancellationToken)
        {
            if (!_userContext.IdLicencia.HasValue)
            {
                return OperationResult<PreparacionImportacion>.Failure(
                    "No hay una licencia activa para importar.", "NO_LICENSE");
            }

            var idCampania = _userContext.IdCampaña;
            if (!idCampania.HasValue)
            {
                return OperationResult<PreparacionImportacion>.Failure(
                    "No hay una campaña activa para importar.", "NO_CAMPAIGN");
            }

            var campania = await _unitOfWork.Repository<Campania>().Query()
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == idCampania.Value, cancellationToken);
            if (campania == null)
            {
                return OperationResult<PreparacionImportacion>.Failure(
                    "La campaña activa no existe o no pertenece a su licencia.", "NO_CAMPAIGN");
            }

            if (campania.EstadosCampania == EnumClass.EstadosCamapaña.Finalizada)
            {
                return OperationResult<PreparacionImportacion>.Failure(
                    "La campaña activa está finalizada; no se pueden importar campos o lotes.",
                    "CAMPAIGN_FINALIZED");
            }

            if (campania.EstadosCampania == EnumClass.EstadosCamapaña.Cancelada)
            {
                return OperationResult<PreparacionImportacion>.Failure(
                    "La campaña activa está cancelada; no se pueden importar campos o lotes.",
                    "CAMPAIGN_CANCELLED");
            }

            if (contenido == null || contenido.Length == 0)
            {
                return OperationResult<PreparacionImportacion>.Failure(
                    "El archivo está vacío.", "ARCHIVO_VACIO");
            }

            if (contenido.Length > MaxBytes)
            {
                return OperationResult<PreparacionImportacion>.Failure(
                    "El archivo supera el tamaño máximo permitido.", "LIMITE_EXCEDIDO");
            }

            var parseo = Parsear(nombreArchivo, contenido);
            if (!parseo.Success)
            {
                return OperationResult<PreparacionImportacion>.Failure(
                    parseo.ErrorMessage, parseo.ErrorCode);
            }

            var resultado = parseo.Data!;
            var campoPorDefectoNormalizado = (campoPorDefecto ?? string.Empty).Trim();

            foreach (var fila in resultado.Filas)
            {
                if (string.IsNullOrWhiteSpace(fila.CampoNombre))
                    fila.CampoNombre = campoPorDefectoNormalizado;
                if (string.IsNullOrWhiteSpace(fila.CampoNombre))
                    fila.CampoNombre = resultado.CampoArchivo;

                ValidarFila(fila);
            }

            var camposSoloVistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var lotesVistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var fila in resultado.Filas)
            {
                var nombreCampo = fila.CampoNombre!.Trim();
                var nombreLote = fila.LoteNombre!.Trim();

                if (nombreCampo.Length == 0)
                    continue;

                if (nombreLote.Length > 0)
                {
                    var clave = nombreCampo + "\u001F" + nombreLote;
                    if (!lotesVistos.Add(clave))
                        fila.Errores.Add("El lote está repetido en el archivo.");
                }
                else if (!camposSoloVistos.Add(nombreCampo))
                {
                    fila.Errores.Add("El campo está repetido en el archivo.");
                }
            }

            var camposExistentes = await _unitOfWork.Repository<Campo>().Query()
                .AsNoTracking()
                .Select(c => new { c.Id, c.Nombre })
                .ToListAsync(cancellationToken);

            var mapaCampos = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var campo in camposExistentes)
                mapaCampos.TryAdd(campo.Nombre.Trim(), campo.Id);

            var lotesExistentes = await _unitOfWork.Repository<Lote>().Query()
                .AsNoTracking()
                .Where(l => l.IdCampania == idCampania.Value)
                .Select(l => new { l.IdCampo, l.Nombre })
                .ToListAsync(cancellationToken);

            var lotesPorCampo = new Dictionary<int, HashSet<string>>();
            foreach (var lote in lotesExistentes)
            {
                if (!lotesPorCampo.TryGetValue(lote.IdCampo, out var nombres))
                {
                    nombres = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    lotesPorCampo[lote.IdCampo] = nombres;
                }

                nombres.Add(lote.Nombre.Trim());
            }

            var camposNuevosEnArchivo = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var fila in resultado.Filas)
            {
                if (fila.Errores.Count > 0)
                {
                    fila.Estado = EstadoError;
                    fila.Mensaje = string.Join(" ", fila.Errores);
                    continue;
                }

                var nombreCampo = fila.CampoNombre!.Trim();
                var nombreLote = fila.LoteNombre!.Trim();
                var existeCampo = mapaCampos.TryGetValue(nombreCampo, out var campoIdExistente);
                var campoYaPrevisto = existeCampo || camposNuevosEnArchivo.Contains(nombreCampo);

                if (!campoYaPrevisto && !fila.Latitud.HasValue)
                {
                    fila.Errores.Add("El campo nuevo requiere latitud y longitud o un polígono con coordenadas.");
                    fila.Estado = EstadoError;
                    fila.Mensaje = string.Join(" ", fila.Errores);
                    continue;
                }

                if (!campoYaPrevisto)
                    camposNuevosEnArchivo.Add(nombreCampo);

                if (nombreLote.Length == 0)
                {
                    if (existeCampo)
                    {
                        fila.Estado = EstadoOmitida;
                        fila.Mensaje = "El campo ya existe en la licencia.";
                    }
                    else
                    {
                        fila.Estado = EstadoValida;
                        fila.Mensaje = "Se creará el campo.";
                    }
                    continue;
                }

                var loteExiste = existeCampo
                    && lotesPorCampo.TryGetValue(campoIdExistente, out var nombresDelCampo)
                    && nombresDelCampo.Contains(nombreLote);

                if (loteExiste)
                {
                    fila.Estado = EstadoOmitida;
                    fila.Mensaje = "El lote ya existe en el campo y la campaña activa.";
                }
                else if (existeCampo)
                {
                    fila.Estado = EstadoValida;
                    fila.Mensaje = "Se creará el lote en el campo existente.";
                }
                else
                {
                    fila.Estado = EstadoValida;
                    fila.Mensaje = "Se creará el campo y el lote.";
                }
            }

            return OperationResult<PreparacionImportacion>.SuccessResult(new PreparacionImportacion
            {
                Resultado = resultado,
                CamposExistentes = mapaCampos
            });
        }

        private static void ValidarFila(FilaCruda fila)
        {
            fila.CampoNombre = (fila.CampoNombre ?? string.Empty).Trim();
            fila.LoteNombre = (fila.LoteNombre ?? string.Empty).Trim();
            fila.Ubicacion = string.IsNullOrWhiteSpace(fila.Ubicacion) ? null : fila.Ubicacion.Trim();

            if (fila.CampoNombre.Length == 0)
                fila.Errores.Add("El nombre del campo es obligatorio.");
            else if (fila.CampoNombre.Length > 150)
                fila.Errores.Add("El nombre del campo no puede superar los 150 caracteres.");

            if (fila.LoteNombre.Length > 150)
                fila.Errores.Add("El nombre del lote no puede superar los 150 caracteres.");

            if (fila.Ubicacion != null && fila.Ubicacion.Length > 250)
                fila.Errores.Add("La ubicación no puede superar los 250 caracteres.");

            if (fila.SuperficieHectareas.HasValue)
            {
                ValidarSuperficie(fila);
            }
            else if (fila.Poligono != null)
            {
                fila.SuperficieHectareas = fila.Poligono.AreaHa;
                ValidarSuperficie(fila);
            }

            if (fila.Latitud.HasValue != fila.Longitud.HasValue)
                fila.Errores.Add("Latitud y longitud deben informarse juntas.");

            if (!fila.Latitud.HasValue && !fila.Longitud.HasValue && fila.Poligono != null)
            {
                fila.Latitud = fila.Poligono.CentroLat;
                fila.Longitud = fila.Poligono.CentroLng;
            }

            if (fila.Latitud.HasValue && (fila.Latitud < -90 || fila.Latitud > 90))
                fila.Errores.Add("La latitud debe estar entre -90 y 90.");

            if (fila.Longitud.HasValue && (fila.Longitud < -180 || fila.Longitud > 180))
                fila.Errores.Add("La longitud debe estar entre -180 y 180.");
        }

        private static void ValidarSuperficie(FilaCruda fila)
        {
            var valor = fila.SuperficieHectareas!.Value;

            if (valor <= 0)
            {
                fila.Errores.Add("La superficie debe ser mayor a 0.");
                return;
            }

            if (valor > 99999999.99m)
            {
                fila.Errores.Add("La superficie supera el máximo permitido.");
                return;
            }

            var redondeada = Math.Round(valor, 2, MidpointRounding.AwayFromZero);
            if (redondeada <= 0)
            {
                fila.Errores.Add("La superficie debe ser mayor a 0.");
                return;
            }

            fila.SuperficieHectareas = redondeada;
        }

        private static ImportacionFilaDto MapFila(FilaCruda fila)
        {
            return new ImportacionFilaDto
            {
                NumeroFila = fila.NumeroFila,
                CampoNombre = fila.CampoNombre,
                LoteNombre = string.IsNullOrWhiteSpace(fila.LoteNombre) ? null : fila.LoteNombre,
                SuperficieHectareas = fila.SuperficieHectareas,
                Latitud = fila.Latitud,
                Longitud = fila.Longitud,
                Ubicacion = fila.Ubicacion,
                TienePoligono = fila.Poligono != null,
                Estado = fila.Estado,
                Mensaje = fila.Mensaje
            };
        }
    }
}
