using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using Microsoft.EntityFrameworkCore;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Siembra inicial común a toda licencia nueva: copia los cultivos y catálogos
    /// globales a las tablas de visibilidad de la licencia. Lo comparten el alta
    /// administrativa (LicenciaService) y el registro público (RegistroService).
    /// Debe ejecutarse dentro de un scope de sistema.
    /// </summary>
    internal static class LicenciaProvisioningHelper
    {
        public static async Task SembrarCatalogosYCultivosAsync(IUnitOfWork unitOfWork, int idLicencia)
        {
            var cultivosGlobales = await unitOfWork.Repository<Cultivo>()
                .Query()
                .Where(c => c.IdLicencia == null)
                .ToListAsync();

            if (cultivosGlobales.Count > 0)
            {
                var licenciasCultivos = cultivosGlobales.Select(c => new LicenciasCultivos
                {
                    IdLicencia = idLicencia,
                    IdCultivo = c.Id,
                    Activo = true,
                    Orden = c.Orden
                }).ToList();

                await unitOfWork.Repository<LicenciasCultivos>().AddRangeAsync(licenciasCultivos);
            }

            var catalogosGlobales = await unitOfWork.Repository<Catalogo>()
                .Query()
                .Where(c => c.IdLicencia == null)
                .ToListAsync();

            if (catalogosGlobales.Count > 0)
            {
                var licenciasCatalogos = catalogosGlobales.Select(c => new LicenciasCatalogos
                {
                    IdLicencia = idLicencia,
                    IdCatalogo = c.Id,
                    Activo = true
                }).ToList();

                await unitOfWork.Repository<LicenciasCatalogos>().AddRangeAsync(licenciasCatalogos);
            }
        }
    }
}
