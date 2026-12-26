using AgroForm.Business.Externos.IA;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Unidades;
using Microsoft.EntityFrameworkCore;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Services
{
    public sealed class CatalogoLicenciaSnapshot
    {
        public Campania? Campania { get; init; }
        public List<Lote> Lotes { get; init; } = new();
        public List<CicloCultivo> CiclosActivos { get; init; } = new();
        public List<Cultivo> Cultivos { get; init; } = new();
        public List<Catalogo> ProductosAgroquimicos { get; init; } = new();
        public List<Catalogo> Nutrientes { get; init; } = new();
        public List<Catalogo> TiposFertilizante { get; init; } = new();
        public List<Catalogo> MetodosAplicacion { get; init; } = new();
        public List<Catalogo> MetodosSiembra { get; init; } = new();
        public List<Producto> ProductosStock { get; init; } = new();
        public List<Deposito> Depositos { get; init; } = new();
        public List<UnidadMedida> Unidades { get; init; } = new();

        public CatalogosIA AExtraccionCatalogos()
        {
            static List<ItemCatalogoIA> AItems(IEnumerable<(int Id, string Nombre)> pares)
                => pares.Select(p => new ItemCatalogoIA { Id = p.Id, Nombre = p.Nombre }).ToList();

            return new CatalogosIA
            {
                IdCampaniaActiva = Campania?.Id,
                Lotes = AItems(Lotes.Select(l => (l.Id, l.Nombre))),
                Cultivos = AItems(Cultivos.Select(c => (c.Id, c.Nombre))),
                ProductosAgroquimicos = AItems(ProductosAgroquimicos.Select(c => (c.Id, c.Nombre))),
                Nutrientes = AItems(Nutrientes.Select(c => (c.Id, c.Nombre))),
                TiposFertilizante = AItems(TiposFertilizante.Select(c => (c.Id, c.Nombre))),
                MetodosAplicacion = AItems(MetodosAplicacion.Select(c => (c.Id, c.Nombre))),
                MetodosSiembra = AItems(MetodosSiembra.Select(c => (c.Id, c.Nombre))),
                Unidades = AItems(Unidades.Select(u => (u.Id, $"{u.Nombre} ({u.Sigla})"))),
                Depositos = AItems(Depositos.Select(d => (d.Id, d.Nombre))),
                ProductosStock = AItems(ProductosStock.Select(p => (p.Id, p.Nombre)))
            };
        }
    }

    /// <summary>
    /// Carga los catálogos reales de la licencia activa respetando los query
    /// filters de tenancy (siempre dentro del scope de la licencia).
    /// </summary>
    public static class CapturaCatalogoHelper
    {
        public static async Task<OperationResult<CatalogoLicenciaSnapshot>> CargarAsync(
            IUnitOfWork unitOfWork,
            int? idCampaniaPreferida,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var campania = await ObtenerCampaniaAsync(unitOfWork, idCampaniaPreferida, cancellationToken);
                if (campania == null)
                {
                    return OperationResult<CatalogoLicenciaSnapshot>.Failure(
                        "No hay una campaña activa para cargar la operación.", "NO_CAMPAIGN");
                }

                if (campania.EstadosCampania == EstadosCamapaña.Finalizada
                    || campania.EstadosCampania == EstadosCamapaña.Cancelada)
                {
                    return OperationResult<CatalogoLicenciaSnapshot>.Failure(
                        "La campaña activa está finalizada o cancelada; no se pueden cargar operaciones.",
                        "NO_CAMPAIGN");
                }

                var lotes = await unitOfWork.Repository<Lote>().Query()
                    .AsNoTracking()
                    .Where(l => l.IdCampania == campania.Id)
                    .ToListAsync(cancellationToken);

                var ciclos = await unitOfWork.Repository<CicloCultivo>().Query()
                    .AsNoTracking()
                    .Where(c => c.IdCampania == campania.Id && c.FechaFin == null)
                    .ToListAsync(cancellationToken);

                var hiddenCatalogos = await unitOfWork.Repository<LicenciasCatalogos>().Query()
                    .AsNoTracking()
                    .Where(lc => !lc.Activo)
                    .Select(lc => lc.IdCatalogo)
                    .ToListAsync(cancellationToken);

                var hiddenCultivos = await unitOfWork.Repository<LicenciasCultivos>().Query()
                    .AsNoTracking()
                    .Where(lc => !lc.Activo)
                    .Select(lc => lc.IdCultivo)
                    .ToListAsync(cancellationToken);

                var cultivos = await unitOfWork.Repository<Cultivo>().Query()
                    .AsNoTracking()
                    .Where(c => c.Activo && (c.IdLicencia != null || !hiddenCultivos.Contains(c.Id)))
                    .ToListAsync(cancellationToken);

                var catalogos = await unitOfWork.Repository<Catalogo>().Query()
                    .AsNoTracking()
                    .Where(c => c.Activo && (c.IdLicencia != null || !hiddenCatalogos.Contains(c.Id)))
                    .ToListAsync(cancellationToken);

                var productosStock = await unitOfWork.Repository<Producto>().Query()
                    .AsNoTracking()
                    .Where(p => p.Activo)
                    .ToListAsync(cancellationToken);

                var depositos = await unitOfWork.Repository<Deposito>().Query()
                    .AsNoTracking()
                    .Where(d => d.Activo)
                    .ToListAsync(cancellationToken);

                var unidades = await unitOfWork.Repository<UnidadMedida>().Query()
                    .AsNoTracking()
                    .Where(u => u.Activo)
                    .ToListAsync(cancellationToken);

                var snapshot = new CatalogoLicenciaSnapshot
                {
                    Campania = campania,
                    Lotes = lotes,
                    CiclosActivos = ciclos,
                    Cultivos = cultivos,
                    ProductosAgroquimicos = catalogos.Where(c => c.Tipo == TipoCatalogoEnum.ProductoAgroquimico).ToList(),
                    Nutrientes = catalogos.Where(c => c.Tipo == TipoCatalogoEnum.Nutriente).ToList(),
                    TiposFertilizante = catalogos.Where(c => c.Tipo == TipoCatalogoEnum.TipoFertilizante).ToList(),
                    MetodosAplicacion = catalogos.Where(c => c.Tipo == TipoCatalogoEnum.MetodoAplicacion).ToList(),
                    MetodosSiembra = catalogos.Where(c => c.Tipo == TipoCatalogoEnum.MetodoSiembra).ToList(),
                    ProductosStock = productosStock,
                    Depositos = depositos,
                    Unidades = unidades
                };

                return OperationResult<CatalogoLicenciaSnapshot>.SuccessResult(snapshot);
            }
            catch (Exception)
            {
                return OperationResult<CatalogoLicenciaSnapshot>.Failure(
                    "No se pudieron cargar los catálogos de la licencia.", "DATABASE_ERROR");
            }
        }

        private static async Task<Campania?> ObtenerCampaniaAsync(
            IUnitOfWork unitOfWork,
            int? idCampaniaPreferida,
            CancellationToken cancellationToken)
        {
            if (idCampaniaPreferida.HasValue)
            {
                var preferida = await unitOfWork.Repository<Campania>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(c => c.Id == idCampaniaPreferida.Value, cancellationToken);
                if (preferida != null)
                    return preferida;
            }

            var candidatas = await unitOfWork.Repository<Campania>().Query()
                .AsNoTracking()
                .Where(c => c.EstadosCampania == EstadosCamapaña.EnCurso
                         || c.EstadosCampania == EstadosCamapaña.Planificada)
                .ToListAsync(cancellationToken);

            return candidatas
                .OrderByDescending(c => c.EstadosCampania == EstadosCamapaña.EnCurso)
                .ThenByDescending(c => c.FechaInicio)
                .FirstOrDefault();
        }
    }
}
