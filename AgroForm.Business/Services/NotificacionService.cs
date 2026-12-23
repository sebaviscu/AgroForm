using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.Globalization;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Services
{
    public class NotificacionService : ServiceBase<Notificacion>, INotificacionService
    {
        private const int LimitePendientes = 20;
        private const string MensajeGranizo = "Granizo confirmado desde aviso de lluvia automática";

        public NotificacionService(
            IUnitOfWork unitOfWork,
            ILogger<ServiceBase<Notificacion>> logger,
            IUserContext userContext)
            : base(unitOfWork, logger, userContext)
        {
        }

        public async Task<OperationResult<int>> CrearAvisosLluviaAsync(
            int idLicencia,
            DateTime fecha,
            int cantidadCampos,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var administradores = await _unitOfWork.Repository<Usuario>().Query()
                    .Where(u => u.IdLicencia == idLicencia
                             && u.Rol == Roles.Administrador
                             && u.Activo)
                    .Select(u => u.Id)
                    .ToListAsync(cancellationToken);

                if (administradores.Count == 0)
                    return OperationResult<int>.SuccessResult(0);

                var desde = fecha.Date;
                var hasta = desde.AddDays(1);
                var mensaje = FormatearMensajeLluvia(cantidadCampos, desde);
                var notificacionesRepo = _unitOfWork.Repository<Notificacion>();
                var creadas = 0;

                foreach (var idUsuario in administradores)
                {
                    var existente = await notificacionesRepo.Query()
                        .FirstOrDefaultAsync(n => n.IdLicencia == idLicencia
                                               && n.IdUsuario == idUsuario
                                               && n.Tipo == TipoNotificacion.LluviaAutomatica
                                               && n.FechaReferencia >= desde
                                               && n.FechaReferencia < hasta,
                            cancellationToken);

                    if (existente != null)
                    {
                        // Reintento del mismo día: conserva Leida/FechaLeida y actualiza el resumen.
                        existente.Mensaje = mensaje;
                        continue;
                    }

                    var nueva = new Notificacion
                    {
                        IdLicencia = idLicencia,
                        IdUsuario = idUsuario,
                        Tipo = TipoNotificacion.LluviaAutomatica,
                        FechaReferencia = desde,
                        Mensaje = mensaje,
                        Leida = false
                    };

                    await notificacionesRepo.AddAsync(nueva);
                    creadas++;
                }

                try
                {
                    await _unitOfWork.SaveAsync();
                    return OperationResult<int>.SuccessResult(creadas);
                }
                catch (DbUpdateException ex) when (EsColisionIndiceUnicoAviso(ex))
                {
                    // Dos jobs simultáneos pueden colisionar con el índice único del
                    // grupo (licencia/usuario/tipo/fecha): el aviso ya existe.
                    _logger.LogWarning(ex, "Colisión al crear avisos de lluvia para la licencia {IdLicencia} y fecha {Fecha}", idLicencia, fecha);
                    DescartarCambiosDeNotificaciones();
                    return OperationResult<int>.SuccessResult(0);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al crear avisos de lluvia para la licencia {IdLicencia} y fecha {Fecha}", idLicencia, fecha);
                return OperationResult<int>.Failure("Ocurrió un problema al registrar los avisos de lluvia.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<List<NotificacionPendienteDto>>> GetPendientesAsync(
            CancellationToken cancellationToken = default)
        {
            try
            {
                var notificaciones = await _repository.Query()
                    .Where(n => n.IdUsuario == _userContext.IdUsuario
                             && !n.Leida
                             && n.Tipo == TipoNotificacion.LluviaAutomatica)
                    .OrderByDescending(n => n.FechaReferencia)
                    .Take(LimitePendientes)
                    .ToListAsync(cancellationToken);

                var registrosRepo = _unitOfWork.Repository<RegistroClima>();
                var ahora = TimeHelper.GetArgentinaTime();
                var huboCambios = false;
                var pendientes = new List<NotificacionPendienteDto>();

                foreach (var notificacion in notificaciones)
                {
                    var desde = notificacion.FechaReferencia.Date;
                    var hasta = desde.AddDays(1);

                    var cantidadCampos = await registrosRepo.Query()
                        .CountAsync(r => r.IdLicencia == notificacion.IdLicencia
                                      && r.TipoClima == TipoClima.Lluvia
                                      && r.Origen == OrigenRegistroClima.Automatico
                                      && r.Fecha >= desde
                                      && r.Fecha < hasta,
                            cancellationToken);

                    if (cantidadCampos == 0)
                    {
                        // El aviso ya no tiene registros automáticos de lluvia: se descarta.
                        notificacion.Leida = true;
                        notificacion.FechaLeida = ahora;
                        huboCambios = true;
                        continue;
                    }

                    pendientes.Add(new NotificacionPendienteDto
                    {
                        Id = notificacion.Id,
                        FechaReferencia = notificacion.FechaReferencia,
                        Mensaje = notificacion.Mensaje,
                        CantidadCampos = cantidadCampos
                    });
                }

                if (huboCambios)
                    await _unitOfWork.SaveAsync();

                return OperationResult<List<NotificacionPendienteDto>>.SuccessResult(pendientes);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener los avisos de lluvia pendientes");
                return OperationResult<List<NotificacionPendienteDto>>.Failure(
                    "Ocurrió un problema al obtener los avisos pendientes.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<List<AvisoSuscripcionDto>>> GetAvisosSuscripcionAsync(
            CancellationToken cancellationToken = default)
        {
            try
            {
                var avisos = await _repository.Query()
                    .AsNoTracking()
                    .Where(n => n.IdUsuario == _userContext.IdUsuario
                             && !n.Leida
                             && n.Tipo == TipoNotificacion.Suscripcion)
                    .OrderByDescending(n => n.FechaReferencia)
                    .ThenByDescending(n => n.Id)
                    .Take(LimitePendientes)
                    .Select(n => new AvisoSuscripcionDto
                    {
                        Id = n.Id,
                        FechaReferencia = n.FechaReferencia,
                        Mensaje = n.Mensaje
                    })
                    .ToListAsync(cancellationToken);

                return OperationResult<List<AvisoSuscripcionDto>>.SuccessResult(avisos);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener los avisos de suscripción");
                return OperationResult<List<AvisoSuscripcionDto>>.Failure(
                    "Ocurrió un problema al obtener los avisos de suscripción.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult> MarcarLeidaSuscripcionAsync(
            int idNotificacion,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var notificacion = await _repository.Query()
                    .FirstOrDefaultAsync(n => n.Id == idNotificacion
                                           && n.IdUsuario == _userContext.IdUsuario
                                           && n.Tipo == TipoNotificacion.Suscripcion,
                        cancellationToken);

                if (notificacion == null)
                    return OperationResult.Failure("No se encontró el aviso.", "NOT_FOUND");

                if (!notificacion.Leida)
                {
                    notificacion.Leida = true;
                    notificacion.FechaLeida = TimeHelper.GetArgentinaTime();
                    await _unitOfWork.SaveAsync();
                }

                return OperationResult.SuccessResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al marcar como leído el aviso de suscripción {IdNotificacion}", idNotificacion);
                return OperationResult.Failure("Ocurrió un problema al marcar el aviso como leído.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<AvisoLluviaDto>> GetAvisoLluviaAsync(
            int idNotificacion,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var notificacion = await _repository.Query()
                    .FirstOrDefaultAsync(n => n.Id == idNotificacion
                                           && n.IdUsuario == _userContext.IdUsuario
                                           && n.Tipo == TipoNotificacion.LluviaAutomatica,
                        cancellationToken);

                if (notificacion == null)
                    return OperationResult<AvisoLluviaDto>.Failure("No se encontró el aviso.", "NOT_FOUND");

                var desde = notificacion.FechaReferencia.Date;
                var hasta = desde.AddDays(1);
                var registrosRepo = _unitOfWork.Repository<RegistroClima>();

                var registros = await registrosRepo.Query()
                    .Include(r => r.Campo)
                    .Where(r => r.IdLicencia == notificacion.IdLicencia
                             && r.TipoClima == TipoClima.Lluvia
                             && r.Origen == OrigenRegistroClima.Automatico
                             && r.Fecha >= desde
                             && r.Fecha < hasta)
                    .ToListAsync(cancellationToken);

                var camposConGranizo = await registrosRepo.Query()
                    .Where(r => r.IdLicencia == notificacion.IdLicencia
                             && r.TipoClima == TipoClima.Granizo
                             && r.Fecha >= desde
                             && r.Fecha < hasta)
                    .Select(r => r.IdCampo)
                    .Distinct()
                    .ToListAsync(cancellationToken);

                var setGranizo = camposConGranizo.ToHashSet();

                var items = registros
                    .OrderBy(r => r.Campo.Nombre)
                    .ThenBy(r => r.IdCampo)
                    .Select(r => new AvisoLluviaItemDto
                    {
                        IdRegistroClima = r.Id,
                        IdCampo = r.IdCampo,
                        CampoNombre = r.Campo.Nombre,
                        Fecha = r.Fecha,
                        Milimetros = r.Milimetros,
                        Confirmado = r.Confirmado,
                        HuboGranizo = setGranizo.Contains(r.IdCampo)
                    })
                    .ToList();

                var aviso = new AvisoLluviaDto
                {
                    Id = notificacion.Id,
                    IdNotificacion = notificacion.Id,
                    FechaReferencia = notificacion.FechaReferencia,
                    Mensaje = notificacion.Mensaje,
                    Items = items
                };

                if (items.Count == 0 && !notificacion.Leida)
                {
                    notificacion.Leida = true;
                    notificacion.FechaLeida = TimeHelper.GetArgentinaTime();
                    await _unitOfWork.SaveAsync();
                }

                return OperationResult<AvisoLluviaDto>.SuccessResult(aviso);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener el aviso de lluvia {IdNotificacion}", idNotificacion);
                return OperationResult<AvisoLluviaDto>.Failure(
                    "Ocurrió un problema al obtener el aviso de lluvia.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<ConfirmarLluviaResultadoDto>> ConfirmarLluviaAsync(
            ConfirmarLluviaRequestDto request,
            CancellationToken cancellationToken = default)
        {
            if (request == null)
                return OperationResult<ConfirmarLluviaResultadoDto>.Failure("La solicitud es inválida.", "VALIDATION_ERROR");

            if (request.Items == null || request.Items.Count == 0)
                return OperationResult<ConfirmarLluviaResultadoDto>.Failure(
                    "Debe indicar al menos un registro de lluvia.", "VALIDATION_ERROR");

            try
            {
                var notificacion = await _repository.Query()
                    .FirstOrDefaultAsync(n => n.Id == request.IdNotificacion
                                           && n.IdUsuario == _userContext.IdUsuario
                                           && n.Tipo == TipoNotificacion.LluviaAutomatica,
                        cancellationToken);

                if (notificacion == null)
                    return OperationResult<ConfirmarLluviaResultadoDto>.Failure("No se encontró el aviso.", "NOT_FOUND");

                var desde = notificacion.FechaReferencia.Date;
                var hasta = desde.AddDays(1);
                var registrosRepo = _unitOfWork.Repository<RegistroClima>();

                var registrosLluvia = await registrosRepo.Query()
                    .Where(r => r.IdLicencia == notificacion.IdLicencia
                             && r.TipoClima == TipoClima.Lluvia
                             && r.Origen == OrigenRegistroClima.Automatico
                             && r.Fecha >= desde
                             && r.Fecha < hasta)
                    .ToListAsync(cancellationToken);

                // Todas las validaciones se hacen antes de modificar cualquier entidad.
                if (request.Items.Any(i => i is null || i.IdRegistroClima <= 0))
                    return OperationResult<ConfirmarLluviaResultadoDto>.Failure(
                        "Los ítems del aviso contienen registros inválidos.", "VALIDATION_ERROR");

                var idsSolicitados = request.Items.Select(i => i.IdRegistroClima).ToList();
                if (idsSolicitados.Count != idsSolicitados.Distinct().Count())
                    return OperationResult<ConfirmarLluviaResultadoDto>.Failure(
                        "Los ítems del aviso contienen registros duplicados.", "VALIDATION_ERROR");

                var idsRegistros = registrosLluvia.Select(r => r.Id).OrderBy(id => id).ToList();
                if (!idsSolicitados.OrderBy(id => id).SequenceEqual(idsRegistros))
                    return OperationResult<ConfirmarLluviaResultadoDto>.Failure(
                        "Los ítems del aviso no coinciden con los registros de lluvia del día.", "VALIDATION_ERROR");

                var itemsValidados = new List<(int IdRegistroClima, decimal Milimetros, bool HuboGranizo)>();
                foreach (var item in request.Items)
                {
                    if (item.Milimetros < 0.1m || item.Milimetros > 999.9m)
                        return OperationResult<ConfirmarLluviaResultadoDto>.Failure(
                            "Los milímetros deben estar entre 0,1 y 999,9.", "VALIDATION_ERROR");

                    itemsValidados.Add((
                        item.IdRegistroClima,
                        Math.Round(item.Milimetros, 1, MidpointRounding.AwayFromZero),
                        item.HuboGranizo));
                }

                var registrosPorId = registrosLluvia.ToDictionary(r => r.Id);
                var registrosGranizo = await registrosRepo.Query()
                    .Where(r => r.IdLicencia == notificacion.IdLicencia
                             && r.TipoClima == TipoClima.Granizo
                             && r.Fecha >= desde
                             && r.Fecha < hasta)
                    .ToListAsync(cancellationToken);

                var resultado = new ConfirmarLluviaResultadoDto();

                foreach (var item in itemsValidados)
                {
                    var registro = registrosPorId[item.IdRegistroClima];
                    var milimetrosActuales = Math.Round(registro.Milimetros, 1, MidpointRounding.AwayFromZero);

                    if (item.Milimetros != milimetrosActuales)
                    {
                        registro.Milimetros = item.Milimetros;
                        registro.Origen = OrigenRegistroClima.Manual;
                        registro.Fuente = null;
                        registro.ClaveExterna = null;
                        resultado.RegistrosModificados++;
                    }

                    registro.Confirmado = true;
                    resultado.RegistrosConfirmados++;

                    var granizosDelCampo = registrosGranizo.Where(g => g.IdCampo == registro.IdCampo).ToList();

                    if (item.HuboGranizo)
                    {
                        if (granizosDelCampo.Count == 0)
                        {
                            var nuevoGranizo = new RegistroClima
                            {
                                IdLicencia = notificacion.IdLicencia,
                                IdCampo = registro.IdCampo,
                                IdCampania = registro.IdCampania,
                                Fecha = registro.Fecha.Date,
                                TipoClima = TipoClima.Granizo,
                                Milimetros = 0m,
                                Origen = OrigenRegistroClima.Manual,
                                Fuente = null,
                                ClaveExterna = null,
                                Confirmado = true,
                                Observaciones = MensajeGranizo
                            };

                            await registrosRepo.AddAsync(nuevoGranizo);
                            registrosGranizo.Add(nuevoGranizo);
                            resultado.GranizoCreado++;
                        }
                    }
                    else if (granizosDelCampo.Count > 0)
                    {
                        foreach (var granizo in granizosDelCampo)
                        {
                            await registrosRepo.DeleteAsync(granizo);
                            registrosGranizo.Remove(granizo);
                            resultado.GranizoEliminado++;
                        }
                    }
                }

                var notificacionesGrupo = await _repository.Query()
                    .Where(n => n.IdLicencia == notificacion.IdLicencia
                             && n.Tipo == TipoNotificacion.LluviaAutomatica
                             && n.FechaReferencia >= desde
                             && n.FechaReferencia < hasta
                             && !n.Leida)
                    .ToListAsync(cancellationToken);

                var ahora = TimeHelper.GetArgentinaTime();
                foreach (var notificacionGrupo in notificacionesGrupo)
                {
                    notificacionGrupo.Leida = true;
                    notificacionGrupo.FechaLeida = ahora;
                }

                await _unitOfWork.SaveAsync();
                return OperationResult<ConfirmarLluviaResultadoDto>.SuccessResult(resultado);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al confirmar la lluvia del aviso {IdNotificacion}", request.IdNotificacion);
                return OperationResult<ConfirmarLluviaResultadoDto>.Failure(
                    "Ocurrió un problema al confirmar los datos de lluvia.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult> MarcarLeidaAsync(
            int idNotificacion,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var notificacion = await _repository.Query()
                    .FirstOrDefaultAsync(n => n.Id == idNotificacion
                                           && n.IdUsuario == _userContext.IdUsuario
                                           && n.Tipo == TipoNotificacion.LluviaAutomatica,
                        cancellationToken);

                if (notificacion == null)
                    return OperationResult.Failure("No se encontró el aviso.", "NOT_FOUND");

                if (!notificacion.Leida)
                {
                    notificacion.Leida = true;
                    notificacion.FechaLeida = TimeHelper.GetArgentinaTime();
                    await _unitOfWork.SaveAsync();
                }

                return OperationResult.SuccessResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al marcar como leída la notificación {IdNotificacion}", idNotificacion);
                return OperationResult.Failure("Ocurrió un problema al marcar el aviso como leído.", "DATABASE_ERROR");
            }
        }

        public async Task SincronizarAvisosLluviaAsync(
            int idLicencia,
            DateTime fecha,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var desde = fecha.Date;
                var hasta = desde.AddDays(1);

                var cantidadCampos = await _unitOfWork.Repository<RegistroClima>().Query()
                    .CountAsync(r => r.IdLicencia == idLicencia
                                  && r.TipoClima == TipoClima.Lluvia
                                  && r.Origen == OrigenRegistroClima.Automatico
                                  && r.Fecha >= desde
                                  && r.Fecha < hasta,
                        cancellationToken);

                var notificaciones = await _repository.Query()
                    .Where(n => n.IdLicencia == idLicencia
                             && n.Tipo == TipoNotificacion.LluviaAutomatica
                             && n.FechaReferencia >= desde
                             && n.FechaReferencia < hasta)
                    .ToListAsync(cancellationToken);

                var huboCambios = false;

                if (cantidadCampos == 0)
                {
                    var ahora = TimeHelper.GetArgentinaTime();
                    foreach (var notificacion in notificaciones.Where(n => !n.Leida))
                    {
                        notificacion.Leida = true;
                        notificacion.FechaLeida = ahora;
                        huboCambios = true;
                    }
                }
                else
                {
                    var mensaje = FormatearMensajeLluvia(cantidadCampos, desde);
                    foreach (var notificacion in notificaciones)
                    {
                        if (notificacion.Mensaje != mensaje)
                        {
                            notificacion.Mensaje = mensaje;
                            huboCambios = true;
                        }
                    }
                }

                if (huboCambios)
                    await _unitOfWork.SaveAsync();
            }
            catch (Exception ex)
            {
                // El caller (CRUD de clima) no debe fallar por no poder sincronizar el aviso.
                _logger.LogWarning(ex, "No se pudieron sincronizar los avisos de lluvia de la licencia {IdLicencia} para la fecha {Fecha}", idLicencia, fecha);
            }
        }

        private static bool EsColisionIndiceUnicoAviso(DbUpdateException ex)
        {
            var mensaje = ex.InnerException?.Message ?? ex.Message;

            return mensaje.Contains("UX_Notificaciones_IdLicencia_IdUsuario_Tipo_FechaReferencia", StringComparison.OrdinalIgnoreCase)
                || mensaje.Contains("duplicate key", StringComparison.OrdinalIgnoreCase)
                || mensaje.Contains("UNIQUE constraint", StringComparison.OrdinalIgnoreCase);
        }

        private void DescartarCambiosDeNotificaciones()
        {
            var context = _unitOfWork.Context;
            if (context == null)
                return;

            foreach (var entry in context.ChangeTracker.Entries<Notificacion>()
                         .Where(e => e.State == EntityState.Added || e.State == EntityState.Modified)
                         .ToList())
            {
                if (entry.State == EntityState.Modified)
                    entry.CurrentValues.SetValues(entry.OriginalValues);

                entry.State = EntityState.Detached;
            }
        }

        private static string FormatearMensajeLluvia(int cantidadCampos, DateTime fecha)
        {
            var cultura = CultureInfo.GetCultureInfo("es-AR");
            var fechaTexto = fecha.ToString("dd/MM/yyyy", cultura);
            var cantidad = cantidadCampos <= 0 ? 1 : cantidadCampos;

            return cantidad == 1
                ? $"Se registró una lluvia automática en 1 campo el {fechaTexto}."
                : $"Se registraron lluvias automáticas en {cantidad} campos el {fechaTexto}.";
        }
    }
}
