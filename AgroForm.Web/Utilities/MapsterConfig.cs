using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Web.Models;
using Mapster;

namespace AgroForm.Web.Utilities
{
    public static class MapsterConfig
    {
        // TimeHelper ya devuelve la hora de Argentina; no usar IDs de zona
        // dependientes de Windows para que el arranque funcione también en Linux.
        public static DateTime DateTimeNowArg = TimeHelper.GetArgentinaTime();

        public static void Configure()
        {
            // Configuración global de Mapster
            TypeAdapterConfig.GlobalSettings.Default.PreserveReference(true);
            TypeAdapterConfig.GlobalSettings.Default.MaxDepth(3);

            // Un DTO de entrada no puede fijar la auditoría de una entidad: el
            // servidor la completa en AppDbContext.AplicarAuditoria. Solo se
            // ignoran destinos declarados en EntityBase, por lo que el mapeo
            // entidad -> VM (lectura) sigue exponiendo la auditoría real.
            TypeAdapterConfig.GlobalSettings.Default.IgnoreMember((member, side) =>
                side == MemberSide.Destination
                && member.Info is System.Reflection.PropertyInfo propiedad
                && typeof(EntityBase).IsAssignableFrom(propiedad.DeclaringType)
                && (propiedad.Name == nameof(EntityBase.RegistrationDate)
                    || propiedad.Name == nameof(EntityBase.RegistrationUser)
                    || propiedad.Name == nameof(EntityBase.ModificationDate)
                    || propiedad.Name == nameof(EntityBase.ModificationUser)));

            // Mapeos complejos con configuración personalizada (solo los necesarios)
            
            // Mapeo para PrecioGrano -> PrecioGranoVM (nombres de cultivo/campaña y moneda)
            TypeAdapterConfig<PrecioGrano, PrecioGranoVM>.NewConfig()
                .Map(dest => dest.EsDolar, src => src.IdMoneda == (int)AgroForm.Model.EnumClass.Monedas.DolarOficial)
                .Map(dest => dest.CultivoNombre, src => src.Cultivo != null ? src.Cultivo.Nombre : null)
                .Map(dest => dest.CampaniaNombre, src => src.Campania != null ? src.Campania.Nombre : null);

            // Mapeo para VentaGrano -> VentaGranoVM (nombres de cultivo/lote y moneda)
            TypeAdapterConfig<VentaGrano, VentaGranoVM>.NewConfig()
                .Map(dest => dest.EsDolar, src => src.IdMoneda == (int)AgroForm.Model.EnumClass.Monedas.DolarOficial)
                .Map(dest => dest.CultivoNombre, src => src.Cultivo != null ? src.Cultivo.Nombre : null)
                .Map(dest => dest.LoteNombre, src => src.Lote != null ? src.Lote.Nombre : null)
                .Map(dest => dest.MonedaCodigo, src => src.Moneda != null ? src.Moneda.Codigo : null);

            // Mapeo para Gasto -> GastoDto (requiere conversión de DateOnly a DateTime)
            TypeAdapterConfig<Gasto, GastoDto>.NewConfig()
                .Map(dest => dest.Fecha, src => src.Fecha.ToDateTime(TimeOnly.MinValue))
                .Map(dest => dest.Descripcion, src => src.TipoGasto.ToString())
                .Map(dest => dest.EsLabor, src => false);
                // Las propiedades Costo, CostoARS, CostoUSD se mapean automáticamente por nombre

            // Mapeo para LaborDTO -> GastoDto (requiere mapeo de propiedades con nombres diferentes)
            TypeAdapterConfig<LaborDTO, GastoDto>.NewConfig()
                .Map(dest => dest.Descripcion, src => src.TipoActividad)
                .Map(dest => dest.EsLabor, src => true);
                // Las demás propiedades se mapean automáticamente por nombre

            // Mapeo para Riego -> RiegoVM (mapea VolumenAgua a VolumenAguaM3 para la vista)
            TypeAdapterConfig<Riego, RiegoVM>.NewConfig()
                .Map(dest => dest.VolumenAguaM3, src => src.VolumenAgua)
                .Map(dest => dest.VolumenAgua, src => src.VolumenAgua)
                .Map(dest => dest.IdUnidadVolumenAgua, src => src.IdUnidadVolumenAgua);
            // Las propiedades HorasRiego, IdMetodoRiego, IdFuenteAgua se mapean automáticamente por nombre

            // Mapeo para Fertilizacion -> FertilizacionVM (mapea propiedades con nombres diferentes)
            TypeAdapterConfig<Fertilizacion, FertilizacionVM>.NewConfig()
                .Map(dest => dest.CantidadKgHa, src => src.Cantidad)
                .Map(dest => dest.Cantidad, src => src.Cantidad)
                .Map(dest => dest.IdUnidadCantidad, src => src.IdUnidadCantidad)
                .Map(dest => dest.DosisKgHa, src => src.Dosis)
                .Map(dest => dest.Dosis, src => src.Dosis)
                .Map(dest => dest.IdUnidadDosis, src => src.IdUnidadDosis);
            // Las propiedades IdNutriente, IdTipoFertilizante, IdMetodoAplicacion se mapean automáticamente por nombre

            // Los siguientes mapeos son redundantes y pueden ser eliminados:
            // - Variedad -> VariedadVM: Mapster mapea automáticamente las propiedades por nombre
            // - Cultivo -> CultivoVM: Mapster mapea automáticamente las colecciones por nombre
            // - Licencia -> LicenciaVM: Mapster mapea automáticamente las colecciones por nombre
        }

        // Métodos de extensión para facilitar el uso
        public static TDestination AdaptTo<TDestination>(this object source)
        {
            return source.Adapt<TDestination>();
        }

        public static TDestination AdaptTo<TSource, TDestination>(this TSource source)
        {
            return source.Adapt<TDestination>();
        }
    }
}
