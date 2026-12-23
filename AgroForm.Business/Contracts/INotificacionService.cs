using AgroForm.Business.Services;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AgroForm.Business.Contracts
{
    public interface INotificacionService
    {
        Task<OperationResult<int>> CrearAvisosLluviaAsync(int idLicencia, DateTime fecha, int cantidadCampos, CancellationToken cancellationToken = default);
        Task<OperationResult<List<NotificacionPendienteDto>>> GetPendientesAsync(CancellationToken cancellationToken = default);
        Task<OperationResult<List<AvisoSuscripcionDto>>> GetAvisosSuscripcionAsync(CancellationToken cancellationToken = default);
        Task<OperationResult> MarcarLeidaSuscripcionAsync(int idNotificacion, CancellationToken cancellationToken = default);
        Task<OperationResult<AvisoLluviaDto>> GetAvisoLluviaAsync(int idNotificacion, CancellationToken cancellationToken = default);
        Task<OperationResult<ConfirmarLluviaResultadoDto>> ConfirmarLluviaAsync(ConfirmarLluviaRequestDto request, CancellationToken cancellationToken = default);
        Task<OperationResult> MarcarLeidaAsync(int idNotificacion, CancellationToken cancellationToken = default);
        Task SincronizarAvisosLluviaAsync(int idLicencia, DateTime fecha, CancellationToken cancellationToken = default);
    }
}
