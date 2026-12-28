using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Resolución server-side de la marca blanca (B5 - branding por cliente):
    /// precedencia marca de cliente → marca de licencia → fallback RindeCampo,
    /// siempre condicionada por el plan (<c>PermiteMarcaAsesor</c>, fail-closed).
    /// El cliente solo se aplica cuando el alcance validado es exclusivo de un
    /// cliente; nunca se infiere desde query string.
    /// </summary>
    public static class MarcaAsesorResolucion
    {
        /// <summary>
        /// Devuelve la marca efectiva para la licencia y, si corresponde, el
        /// cliente indicado. Devuelve null (fallback RindeCampo) si la licencia
        /// es null, el plan no habilita la marca o no hay marca configurada.
        /// </summary>
        public static async Task<MarcaAsesor?> ResolverMarcaEfectivaAsync(
            IUnitOfWork unitOfWork,
            Licencia? licencia,
            int? idClienteAsesor,
            CancellationToken ct = default)
        {
            if (unitOfWork == null || licencia == null)
                return null;

            if (!await PlanCapacidades.PermiteMarcaAsesorAsync(unitOfWork, licencia))
                return null;

            if (idClienteAsesor.HasValue && idClienteAsesor.Value > 0)
            {
                var marcaCliente = await unitOfWork.Repository<MarcaClienteAsesor>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        m => m.IdLicencia == licencia.Id
                            && m.IdClienteAsesor == idClienteAsesor.Value,
                        ct);

                // Una fila de cliente sin nombre comercial (p. ej. solo logo
                // recién subido) no debe tapar la marca de la licencia.
                if (marcaCliente != null && !string.IsNullOrWhiteSpace(marcaCliente.NombreComercial))
                    return MapearMarcaCliente(marcaCliente, licencia.Id);
            }

            return await unitOfWork.Repository<MarcaAsesor>().Query()
                .AsNoTracking()
                .FirstOrDefaultAsync(m => m.IdLicencia == licencia.Id, ct);
        }

        /// <summary>
        /// Devuelve el IdClienteAsesor únicamente si hay lotes y todos los lotes
        /// de la campaña (o del campo indicado dentro de la campaña) pertenecen
        /// al mismo cliente no nulo. Si hay mezcla, lotes sin cliente o no hay
        /// datos, devuelve null.
        /// </summary>
        public static async Task<int?> ObtenerIdClienteExclusivoCampaniaAsync(
            IUnitOfWork unitOfWork,
            int idLicencia,
            int idCampania,
            int? idCampo = null,
            CancellationToken ct = default)
        {
            if (idLicencia <= 0 || idCampania <= 0)
                return null;

            if (idCampo.HasValue && idCampo.Value <= 0)
                return null;

            var query = unitOfWork.Repository<Lote>().Query()
                .AsNoTracking()
                .Include(l => l.Campo)
                .Where(l => l.IdLicencia == idLicencia && l.IdCampania == idCampania);

            if (idCampo.HasValue)
                query = query.Where(l => l.IdCampo == idCampo.Value);

            var lotes = await query.ToListAsync(ct);
            if (lotes.Count == 0)
                return null;

            int? clienteUnico = null;
            foreach (var lote in lotes)
            {
                var campo = lote.Campo;
                if (campo == null || !campo.IdClienteAsesor.HasValue || campo.IdLicencia != idLicencia)
                    return null;

                var idCliente = campo.IdClienteAsesor.Value;
                if (!clienteUnico.HasValue)
                    clienteUnico = idCliente;
                else if (clienteUnico.Value != idCliente)
                    return null;
            }

            return clienteUnico;
        }

        /// <summary>
        /// Mapea una marca a DTO público aplicando las mismas normalizaciones y
        /// validaciones visuales que el branding por licencia (colores seguros,
        /// logo data URI validado por magic bytes, texto sin controles).
        /// </summary>
        public static MarcaAsesorPublicaDto MapearMarcaPublica(MarcaAsesor? marca)
        {
            if (marca == null)
                return new MarcaAsesorPublicaDto();

            return new MarcaAsesorPublicaDto
            {
                NombreComercial = marca.NombreComercial,
                EmailContacto = marca.EmailContacto,
                TelefonoContacto = marca.TelefonoContacto,
                LogoDataUri = CrearLogoDataUri(marca),
                ColorPrimario = MarcaAsesorBranding.NormalizarColorHexVisual(marca.ColorPrimario),
                ColorSecundario = MarcaAsesorBranding.NormalizarColorHexVisual(marca.ColorSecundario),
                TextoPie = MarcaAsesorBranding.NormalizarTextoPie(marca.TextoPie)
            };
        }

        private static MarcaAsesor MapearMarcaCliente(MarcaClienteAsesor marcaCliente, int idLicencia)
        {
            return new MarcaAsesor
            {
                IdLicencia = idLicencia,
                NombreComercial = marcaCliente.NombreComercial,
                EmailContacto = marcaCliente.EmailContacto,
                TelefonoContacto = marcaCliente.TelefonoContacto,
                ColorPrimario = marcaCliente.ColorPrimario,
                ColorSecundario = marcaCliente.ColorSecundario,
                TextoPie = marcaCliente.TextoPie,
                LogoContenido = marcaCliente.LogoContenido,
                LogoContentType = marcaCliente.LogoContentType,
                LogoVersion = marcaCliente.LogoVersion
            };
        }

        private static string? CrearLogoDataUri(MarcaAsesor? marca)
        {
            if (marca?.LogoContenido is not { Length: > 0 } contenido)
                return null;

            if (!MarcaAsesorService.TryDetectarFormatoImagen(contenido, out var contentType, out _))
                return null;

            return $"data:{contentType};base64,{Convert.ToBase64String(contenido)}";
        }
    }
}
