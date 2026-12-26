using AgroForm.Business.Contracts;
using AgroForm.Model;

namespace AgroForm.Business.Services
{
    public static class CapturaDtoMapper
    {
        public static CapturaEntranteDto ToDto(CapturaEntrante captura, string? usuarioNombre = null)
        {
            return new CapturaEntranteDto
            {
                Id = captura.Id,
                IdUsuario = captura.IdUsuario,
                UsuarioNombre = usuarioNombre,
                Canal = captura.Canal.ToString(),
                ProveedorMessageId = captura.ProveedorMessageId,
                TipoMensaje = captura.TipoMensaje.ToString(),
                Texto = captura.Texto,
                Transcripcion = captura.Transcripcion,
                Borrador = CapturaBorradorJson.Deserializar(captura.BorradorJson),
                Estado = captura.Estado.ToString(),
                IdOperacionResultado = captura.IdOperacionResultado,
                FechaExpira = captura.FechaExpira,
                FechaCreacion = captura.RegistrationDate,
                FechaModificacion = captura.ModificationDate,
                Error = captura.Error
            };
        }
    }
}
