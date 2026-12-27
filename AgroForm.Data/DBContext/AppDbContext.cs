using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Auditoria;
using AgroForm.Model.Satelital;
using AgroForm.Model.Tenancy;
using AgroForm.Model.Unidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.Logging;
using System.Linq.Expressions;
using System.Reflection;

namespace AgroForm.Data.DBContext
{
    public partial class AppDbContext : DbContext
    {
        public readonly ILogger<AppDbContext> _logger;
        private readonly ITenantScopeAccessor _tenantAccessor;

        public AppDbContext(
            DbContextOptions<AppDbContext> options,
            ILogger<AppDbContext> logger,
            ITenantScopeAccessor tenantAccessor)
            : base(options)
        {
            _logger = logger;
            _tenantAccessor = tenantAccessor;
        }

        // Valores leídos por los query filters en tiempo de ejecución.
        // Los filtros leen SIEMPRE el accessor (singleton), nunca estado mutable
        // del contexto, para que el modelo cacheado de EF no quede pegado a un
        // request anterior.
        public int? CurrentLicencia => _tenantAccessor.Current?.IdLicencia;
        public bool HasTenantScope => _tenantAccessor.Current?.IdLicencia.HasValue == true;
        public bool IsSystemScope => _tenantAccessor.Current?.EsScopeSistema == true;
        public bool EsSuperAdmin => _tenantAccessor.Current?.EsSuperAdmin == true;

        /// <summary>
        /// Scope usado por los query filters. Lee solo el valor ambiental para
        /// no quedar pegado al Default de la instancia que construyó el modelo.
        /// </summary>
        private ITenantScope FilterScope => TenantScopeAccessor.AmbientCurrent;

        public DbSet<Licencia> Licencias { get; set; }
        public DbSet<Usuario> Usuarios { get; set; }
        public DbSet<TokenUsuario> TokensUsuario { get; set; }
        public DbSet<EmailEnviado> EmailsEnviados { get; set; }
        public DbSet<PagoLicencia> PagoLicencias { get; set; }
        public DbSet<PlanLicencia> PlanesLicencia { get; set; }
        public DbSet<SuscripcionMercadoPago> SuscripcionesMercadoPago { get; set; }
        public DbSet<PagoSuscripcion> PagosSuscripcion { get; set; }
        public DbSet<EventoWebhookMercadoPago> EventosWebhookMercadoPago { get; set; }
        public DbSet<Campo> Campos { get; set; }
        public DbSet<Lote> Lotes { get; set; }
        public DbSet<Campania> Campanias { get; set; }
        public DbSet<RegistroClima> RegistrosClima { get; set; }
        public DbSet<Notificacion> Notificaciones { get; set; }
        public DbSet<TipoActividad> TiposActividad { get; set; }
        public DbSet<Moneda> Monedas { get; set; }

        public DbSet<Cultivo> Cultivos { get; set; }
        public DbSet<EstadoFenologico> EstadosFenologicos { get; set; }
        public DbSet<Catalogo> Catalogos { get; set; }
        public DbSet<LicenciasCultivos> LicenciasCultivos { get; set; }
        public DbSet<LicenciasCatalogos> LicenciasCatalogos { get; set; }

        public DbSet<Siembra> Siembras { get; set; }
        public DbSet<Riego> Riegos { get; set; }
        public DbSet<Fertilizacion> Fertilizaciones { get; set; }
        public DbSet<Pulverizacion> Pulverizaciones { get; set; }
        public DbSet<Monitoreo> Monitoreos { get; set; }
        public DbSet<AnalisisSuelo> AnalisisSuelos { get; set; }
        public DbSet<Cosecha> Cosechas { get; set; }
        public DbSet<OtraLabor> OtrasLabores { get; set; }
        public DbSet<Acopio> Acopios { get; set; }
        public DbSet<CicloCultivo> CicloCultivos { get; set; }
        public DbSet<ReporteCierreCampania> ReportesCierreCampania { get; set; }
        public DbSet<Gasto> Gastos { get; set; }
        public DbSet<PrecioGrano> PreciosGrano { get; set; }
        public DbSet<OperacionIdempotente> OperacionesIdempotentes { get; set; }
        public DbSet<AdjuntoOperacion> AdjuntosOperacion { get; set; }
        public DbSet<MarcaAsesor> MarcasAsesor { get; set; }
        public DbSet<ReporteCompartido> ReportesCompartidos { get; set; }

        // Stock, depósitos, productos, compras y movimientos (Ola 2)
        public DbSet<Deposito> Depositos { get; set; }
        public DbSet<Producto> Productos { get; set; }
        public DbSet<StockProductoDeposito> StocksProductoDeposito { get; set; }
        public DbSet<MovimientoStock> MovimientosStock { get; set; }
        public DbSet<CompraProducto> ComprasProducto { get; set; }
        public DbSet<CompraProductoDetalle> ComprasProductoDetalle { get; set; }

        // Granos: ventas/ingresos y caché de precios de mercado (Ola 3)
        public DbSet<VentaGrano> VentasGrano { get; set; }
        public DbSet<PrecioMercadoGrano> PreciosMercadoGrano { get; set; }

        // Portal público de solo lectura (Ola 4)
        public DbSet<EnlacePortalPublico> EnlacesPortalPublico { get; set; }

        // Consola SuperAdmin: notas internas y auditoría de acciones
        public DbSet<NotaLicencia> NotasLicencia { get; set; }
        public DbSet<AuditoriaAdmin> AuditoriasAdmin { get; set; }

        // Satelital
        public DbSet<IndiceSatelital> IndicesSatelitales { get; set; }
        public DbSet<LoteGeometria> LotesGeometria { get; set; }
        public DbSet<LogConsultaSatelital> LogsConsultasSatelitales { get; set; }

        public DbSet<UnidadMedida> UnidadesMedida { get; set; }
        public DbSet<CampoLaborUnidad> CamposLaborUnidad { get; set; }
        public DbSet<CampoLaborUnidadPermitida> CamposLaborUnidadPermitida { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // API keys por licencia (T1.2). Se configura explícitamente para
            // fijar tabla, longitudes, índices y FK compuesta de tenant.
            modelBuilder.Entity<ApiKeyLicencia>(entity =>
            {
                entity.ToTable("ApiKeysLicencia");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Nombre).IsRequired().HasMaxLength(150);
                entity.Property(e => e.Prefijo).IsRequired().HasMaxLength(16);
                entity.Property(e => e.Hash).IsRequired().HasMaxLength(64);
                entity.Property(e => e.MotivoRevocacion).HasMaxLength(300);

                entity.HasIndex(e => e.Prefijo)
                    .IsUnique()
                    .HasDatabaseName("UX_ApiKeysLicencia_Prefijo");
                entity.HasIndex(e => e.IdLicencia)
                    .HasDatabaseName("IX_ApiKeysLicencia_IdLicencia");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // Foto opcional por operación offline (labor o gasto). La unicidad
            // por licencia/tipo/entidad garantiza una sola foto por operación.
            modelBuilder.Entity<AdjuntoOperacion>(entity =>
            {
                entity.ToTable("AdjuntoOperacion");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TipoEntidad).IsRequired().HasMaxLength(20);
                entity.Property(e => e.NombreArchivo).IsRequired().HasMaxLength(255);
                entity.Property(e => e.ContentType).IsRequired().HasMaxLength(100);
                entity.Property(e => e.Contenido).IsRequired().HasColumnType("varbinary(max)");

                entity.HasIndex(e => new { e.IdLicencia, e.TipoEntidad, e.IdEntidad })
                    .IsUnique()
                    .HasDatabaseName("UX_AdjuntoOperacion_IdLicencia_TipoEntidad_IdEntidad");
                entity.HasIndex(e => e.IdLicencia)
                    .HasDatabaseName("IX_AdjuntoOperacion_IdLicencia");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // ===============================
            // Configuraciones generales
            // ===============================
            // Nota: Las configuraciones están definidas directamente en OnModelCreating
            // ya que no se utilizan clases IEntityTypeConfiguration separadas

                        

            modelBuilder.Entity<Campo>(entity =>
            {
                entity.ToTable("Campos");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Nombre).IsRequired().HasMaxLength(150);
                entity.Property(e => e.Ubicacion).HasMaxLength(250);
                entity.Property(e => e.SuperficieHectareas).HasColumnType("decimal(10,2)");
                entity.Property(e => e.Latitud).HasColumnType("decimal(18,8)");
                entity.Property(e => e.Longitud).HasColumnType("decimal(18,8)");

                entity.HasIndex(e => e.IdLicencia);

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<Campania>(entity =>
            {
                entity.ToTable("Campanias");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Nombre).IsRequired().HasMaxLength(150);
                entity.HasIndex(e => e.IdLicencia);

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<Lote>(entity =>
            {
                entity.ToTable("Lotes");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Nombre).IsRequired().HasMaxLength(150);
                entity.Property(e => e.SuperficieHectareas).HasColumnType("decimal(10,2)");
                entity.HasIndex(e => e.IdLicencia);

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);


                entity.HasOne(l => l.Campo)
                    .WithMany(c => c.Lotes)
                    .HasForeignKey(l => l.IdCampo)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(l => l.Campania)
                    .WithMany(c => c.Lotes)
                    .HasForeignKey(l => l.IdCampania)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<RegistroClima>(entity =>
            {
                entity.ToTable("RegistrosClima");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Milimetros).HasColumnType("decimal(10,2)");
                entity.Property(e => e.IdCampania).IsRequired(false);
                entity.Property(e => e.Origen)
                    .HasConversion<byte>()
                    .HasColumnType("tinyint")
                    .HasDefaultValue(EnumClass.OrigenRegistroClima.Manual)
                    .IsConcurrencyToken();
                entity.Property(e => e.Fuente).HasMaxLength(50);
                entity.Property(e => e.ClaveExterna).HasMaxLength(100);
                entity.Property(e => e.Confirmado).HasDefaultValue(false).IsConcurrencyToken();
                entity.HasIndex(e => e.IdLicencia);
                entity.HasIndex(e => e.ClaveExterna)
                    .IsUnique()
                    .HasFilter("[ClaveExterna] IS NOT NULL")
                    .HasDatabaseName("UX_RegistrosClima_ClaveExterna");
                entity.HasIndex(e => new { e.IdCampo, e.Fecha });

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);


                entity.HasOne(r => r.Campo)
                    .WithMany(l => l.RegistrosClima)
                    .HasForeignKey(r => r.IdCampo)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(l => l.Campania)
                    .WithMany(c => c.RegistrosClima)
                    .HasForeignKey(l => l.IdCampania)
                    .IsRequired(false)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<Notificacion>(entity =>
            {
                entity.ToTable("Notificaciones");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.FechaReferencia).HasColumnType("datetime");
                entity.Property(e => e.Mensaje).HasMaxLength(500);
                entity.Property(e => e.Leida).HasDefaultValue(false);
                entity.Property(e => e.FechaLeida).HasColumnType("datetime");

                entity.HasIndex(e => e.IdLicencia);
                entity.HasIndex(e => new { e.IdUsuario, e.Leida });
                entity.HasIndex(e => new { e.IdLicencia, e.IdUsuario, e.Tipo, e.FechaReferencia })
                    .IsUnique()
                    .HasDatabaseName("UX_Notificaciones_IdLicencia_IdUsuario_Tipo_FechaReferencia");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.Usuario)
                    .WithMany()
                    .HasForeignKey(e => e.IdUsuario)
                    .OnDelete(DeleteBehavior.NoAction);
            });

            modelBuilder.Entity<Cultivo>(entity =>
            {
                entity.ToTable("Cultivos");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Nombre).IsRequired().HasMaxLength(150);
                entity.Property(e => e.Descripcion).HasMaxLength(500);
                entity.Property(e => e.Color).HasMaxLength(7);
                entity.HasIndex(e => e.IdLicencia);

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<EstadoFenologico>(entity =>
            {
                entity.ToTable("EstadosFenologicos");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Codigo).IsRequired().HasMaxLength(50);
                entity.Property(e => e.Nombre).IsRequired().HasMaxLength(150);
                entity.Property(e => e.Descripcion).HasMaxLength(500);

                entity.HasOne(ef => ef.Cultivo)
                    .WithMany(c => c.EstadosFenologicos)
                    .HasForeignKey(ef => ef.IdCultivo)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(ef => ef.IdLicencia)
                    .OnDelete(DeleteBehavior.NoAction);
            });

            // LicenciasCultivos - Visibility side table
            modelBuilder.Entity<LicenciasCultivos>(entity =>
            {
                entity.ToTable("LicenciasCultivos");
                entity.HasKey(e => e.Id);

                // A license can only have one visibility entry per crop
                entity.HasIndex(e => new { e.IdLicencia, e.IdCultivo }).IsUnique();
                entity.HasIndex(e => e.IdLicencia);
                entity.HasIndex(e => e.IdCultivo);

                entity.HasOne(lc => lc.Licencia)
                    .WithMany()
                    .HasForeignKey(lc => lc.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(lc => lc.Cultivo)
                    .WithMany(c => c.LicenciasCultivos)
                    .HasForeignKey(lc => lc.IdCultivo)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // Catalogo
            modelBuilder.Entity<Catalogo>(entity =>
            {
                entity.ToTable("Catalogos");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Nombre).IsRequired().HasMaxLength(150);
                entity.Property(e => e.Descripcion).HasMaxLength(500);
                entity.HasIndex(e => e.IdLicencia);

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // LicenciasCatalogos - Visibility side table
            modelBuilder.Entity<LicenciasCatalogos>(entity =>
            {
                entity.ToTable("LicenciasCatalogos");
                entity.HasKey(e => e.Id);

                // A license can only have one visibility entry per catalog item
                entity.HasIndex(e => new { e.IdLicencia, e.IdCatalogo }).IsUnique();
                entity.HasIndex(e => e.IdLicencia);
                entity.HasIndex(e => e.IdCatalogo);

                entity.HasOne(lc => lc.Licencia)
                    .WithMany()
                    .HasForeignKey(lc => lc.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(lc => lc.Catalogo)
                    .WithMany(c => c.LicenciasCatalogos)
                    .HasForeignKey(lc => lc.IdCatalogo)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // CicloCultivo
            modelBuilder.Entity<CicloCultivo>(entity =>
            {
                entity.ToTable("CicloCultivos");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.IdLicencia);

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);


                entity.Property(e => e.Epoca)
                    .IsRequired(false);

                entity.HasOne(cc => cc.Lote)
                    .WithMany(l => l.CicloCultivos)
                    .HasForeignKey(cc => cc.IdLote)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(cc => cc.Cultivo)
                    .WithMany()
                    .HasForeignKey(cc => cc.IdCultivo)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(cc => cc.Campania)
                    .WithMany()
                    .HasForeignKey(cc => cc.IdCampania)
                    .OnDelete(DeleteBehavior.Restrict);

            });

            modelBuilder.Entity<Siembra>(entity =>
            {
                entity.ToTable("Siembras");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.IdLicencia);

                // Propiedades base de Actividad

                // Propiedades específicas
                entity.Property(e => e.Superficie).HasColumnType("decimal(10,2)");
                entity.Property(e => e.SuperficieHa).HasColumnType("decimal(18,4)");
                entity.Property(e => e.Densidad).HasColumnType("decimal(10,2)");
                entity.Property(e => e.DensidadSemillaKgHa).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CantidadProductoStock).HasColumnType("decimal(18,4)");

                // FK Unidades
                entity.HasOne(e => e.UnidadSuperficie)
                    .WithMany()
                    .HasForeignKey(e => e.IdUnidadSuperficie)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.IdUnidadSuperficie);

                entity.HasOne(e => e.UnidadDensidad)
                    .WithMany()
                    .HasForeignKey(e => e.IdUnidadDensidad)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.IdUnidadDensidad);

                entity.Property(e => e.Costo).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoARS).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoUSD).HasColumnType("decimal(18,4)");

                // Relaciones base de Actividad
                entity.HasOne(a => a.Lote)
                    .WithMany(l => l.Siembras)
                    .HasForeignKey(a => a.IdLote)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(a => a.TipoActividad)
                    .WithMany()
                    .HasForeignKey(a => a.IdTipoActividad)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.Usuario)
                    .WithMany()
                    .HasForeignKey(a => a.IdUsuario)
                    .OnDelete(DeleteBehavior.Restrict);

                // Relaciones específicas
                entity.HasOne(s => s.Cultivo)
                    .WithMany()
                    .HasForeignKey(s => s.IdCultivo)
                    .OnDelete(DeleteBehavior.Restrict);


                entity.HasOne(s => s.MetodoSiembra)
                    .WithMany()
                    .HasForeignKey(s => s.IdMetodoSiembra)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.Campania)
                    .WithMany()
                    .HasForeignKey(a => a.IdCampania)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(h => h.Moneda)
                    .WithMany()
                    .HasForeignKey(h => h.IdMoneda)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.CicloCultivo)
                    .WithMany(cc => cc.Siembras)
                    .HasForeignKey(a => a.IdCicloCultivo)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // Riego
            modelBuilder.Entity<Riego>(entity =>
            {
                entity.ToTable("Riegos");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.IdLicencia);

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);


                entity.Property(e => e.HorasRiego).HasColumnType("decimal(10,2)");
                entity.Property(e => e.VolumenAgua).HasColumnType("decimal(10,2)");
                entity.Property(e => e.VolumenAguaM3).HasColumnType("decimal(18,4)");

                // FK Unidad
                entity.HasOne(e => e.UnidadVolumenAgua)
                    .WithMany()
                    .HasForeignKey(e => e.IdUnidadVolumenAgua)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.IdUnidadVolumenAgua);

                entity.Property(e => e.Costo).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoARS).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoUSD).HasColumnType("decimal(18,4)");

                // Relaciones base
                entity.HasOne(a => a.Lote)
                    .WithMany(l => l.Riegos)
                    .HasForeignKey(a => a.IdLote)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(a => a.TipoActividad)
                    .WithMany()
                    .HasForeignKey(a => a.IdTipoActividad)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.Usuario)
                    .WithMany()
                    .HasForeignKey(a => a.IdUsuario)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(r => r.MetodoRiego)
                    .WithMany()
                    .HasForeignKey(r => r.IdMetodoRiego)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(r => r.FuenteAgua)
                    .WithMany()
                    .HasForeignKey(r => r.IdFuenteAgua)
                    .IsRequired(false)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.Campania)
                    .WithMany()
                    .HasForeignKey(a => a.IdCampania)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(h => h.Moneda)
                    .WithMany()
                    .HasForeignKey(h => h.IdMoneda)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.CicloCultivo)
                    .WithMany(cc => cc.Riegos)
                    .HasForeignKey(a => a.IdCicloCultivo)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // Fertilizacion
            modelBuilder.Entity<Fertilizacion>(entity =>
            {
                entity.ToTable("Fertilizaciones");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.IdLicencia);

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);


                entity.Property(e => e.Cantidad).HasColumnType("decimal(10,2)");
                entity.Property(e => e.CantidadKgHa).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CantidadProductoStock).HasColumnType("decimal(18,4)");
                entity.Property(e => e.Dosis).HasColumnType("decimal(10,2)");
                entity.Property(e => e.DosisKgHa).HasColumnType("decimal(18,4)");

                // FK Unidades
                entity.HasOne(e => e.UnidadCantidad)
                    .WithMany()
                    .HasForeignKey(e => e.IdUnidadCantidad)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.IdUnidadCantidad);

                entity.HasOne(e => e.UnidadDosis)
                    .WithMany()
                    .HasForeignKey(e => e.IdUnidadDosis)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.IdUnidadDosis);

                entity.Property(e => e.Costo).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoARS).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoUSD).HasColumnType("decimal(18,4)");

                // Relaciones base
                entity.HasOne(a => a.Lote)
                    .WithMany(l => l.Fertilizaciones)
                    .HasForeignKey(a => a.IdLote)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(f => f.Nutriente)
                    .WithMany()
                    .HasForeignKey(f => f.IdNutriente)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(f => f.TipoFertilizante)
                    .WithMany()
                    .HasForeignKey(f => f.IdTipoFertilizante)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(f => f.MetodoAplicacion)
                    .WithMany()
                    .HasForeignKey(f => f.IdMetodoAplicacion)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.TipoActividad)
                    .WithMany()
                    .HasForeignKey(a => a.IdTipoActividad)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.Usuario)
                    .WithMany()
                    .HasForeignKey(a => a.IdUsuario)

                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(a => a.Campania)
                    .WithMany()
                    .HasForeignKey(a => a.IdCampania)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(h => h.Moneda)
                    .WithMany()
                    .HasForeignKey(h => h.IdMoneda)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.CicloCultivo)
                    .WithMany(cc => cc.Fertilizaciones)
                    .HasForeignKey(a => a.IdCicloCultivo)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // Pulverizacion
            modelBuilder.Entity<Pulverizacion>(entity =>
            {
                entity.ToTable("Pulverizaciones");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.IdLicencia);

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.Property(e => e.Volumen).HasColumnType("decimal(10,2)");
                entity.Property(e => e.Dosis).HasColumnType("decimal(10,2)");
                entity.Property(e => e.CantidadProductoStock).HasColumnType("decimal(18,4)");

                // FK Unidades
                entity.HasOne(e => e.UnidadVolumen)
                    .WithMany()
                    .HasForeignKey(e => e.IdUnidadVolumen)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.IdUnidadVolumen);

                entity.HasOne(e => e.UnidadDosis)
                    .WithMany()
                    .HasForeignKey(e => e.IdUnidadDosis)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.IdUnidadDosis);
                entity.Property(e => e.CondicionesClimaticas).HasMaxLength(200);

                entity.Property(e => e.Costo).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoARS).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoUSD).HasColumnType("decimal(18,4)");

                entity.HasOne(p => p.ProductoAgroquimico)
                    .WithMany()
                    .HasForeignKey(p => p.IdProductoAgroquimico)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.Campania)
                    .WithMany()
                    .HasForeignKey(a => a.IdCampania)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.Lote)
                    .WithMany(l => l.Pulverizaciones)
                    .HasForeignKey(a => a.IdLote)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(a => a.TipoActividad)
                    .WithMany()
                    .HasForeignKey(a => a.IdTipoActividad)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.Usuario)
                    .WithMany()
                    .HasForeignKey(a => a.IdUsuario);

                entity.HasOne(h => h.Moneda)
                    .WithMany()
                    .HasForeignKey(h => h.IdMoneda)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.CicloCultivo)
                    .WithMany(cc => cc.Pulverizaciones)
                    .HasForeignKey(a => a.IdCicloCultivo)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // Monitoreo
            modelBuilder.Entity<Monitoreo>(entity =>
            {
                entity.ToTable("Monitoreos");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.IdLicencia);

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);


                entity.Property(e => e.Costo).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoARS).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoUSD).HasColumnType("decimal(18,4)");

                entity.HasOne(m => m.EstadoFenologico)
                    .WithMany()
                    .HasForeignKey(m => m.IdEstadoFenologico)
                    .IsRequired(false)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(m => m.TipoMonitoreo)
                    .WithMany()
                    .HasForeignKey(m => m.IdTipoMonitoreo)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.Campania)
                    .WithMany()
                    .HasForeignKey(a => a.IdCampania)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.Lote)
                    .WithMany(l => l.Monitoreos)
                    .HasForeignKey(a => a.IdLote)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(a => a.TipoActividad)
                    .WithMany()
                    .HasForeignKey(a => a.IdTipoActividad)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.Usuario)
                    .WithMany()
                    .HasForeignKey(a => a.IdUsuario);

                entity.HasOne(h => h.Moneda)
                    .WithMany()
                    .HasForeignKey(h => h.IdMoneda)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.CicloCultivo)
                    .WithMany(cc => cc.Monitoreos)
                    .HasForeignKey(a => a.IdCicloCultivo)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<AnalisisSuelo>(entity =>
            {
                entity.ToTable("AnalisisSuelos");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.IdLicencia);

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);


                entity.Property(e => e.ProfundidadCm).HasColumnType("decimal(10,2)");
                entity.Property(e => e.PH).HasColumnType("decimal(5,2)");
                entity.Property(e => e.MateriaOrganica).HasColumnType("decimal(10,2)");
                entity.Property(e => e.Nitrogeno).HasColumnType("decimal(10,2)");
                entity.Property(e => e.Fosforo).HasColumnType("decimal(10,2)");
                entity.Property(e => e.Potasio).HasColumnType("decimal(10,2)");
                entity.Property(e => e.ConductividadElectrica).HasColumnType("decimal(10,2)");
                entity.Property(e => e.CIC).HasColumnType("decimal(10,2)");
                entity.Property(e => e.Textura).HasMaxLength(50);

                entity.Property(e => e.Costo).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoARS).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoUSD).HasColumnType("decimal(18,4)");

                entity.HasOne(a => a.Lote)
                    .WithMany(l => l.AnalisisSuelos)
                    .HasForeignKey(a => a.IdLote)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(a => a.TipoActividad)
                    .WithMany()
                    .HasForeignKey(a => a.IdTipoActividad)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.Usuario)
                    .WithMany()
                    .HasForeignKey(a => a.IdUsuario)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.Campania)
                    .WithMany()
                    .HasForeignKey(a => a.IdCampania)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.Laboratorio)
                    .WithMany()
                    .HasForeignKey(a => a.IdLaboratorio)
                    .IsRequired(false)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(h => h.Moneda)
                    .WithMany()
                    .HasForeignKey(h => h.IdMoneda)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.CicloCultivo)
                    .WithMany(cc => cc.AnalisisSuelos)
                    .HasForeignKey(a => a.IdCicloCultivo)
                    .OnDelete(DeleteBehavior.Restrict);
            });


            // Cosecha
            modelBuilder.Entity<Cosecha>(entity =>
            {
                entity.ToTable("Cosechas");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.IdLicencia);

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);


                entity.Property(e => e.Rendimiento).HasColumnType("decimal(10,2)");
                entity.Property(e => e.RendimientoTonHa).HasColumnType("decimal(18,4)");
                entity.Property(e => e.HumedadGrano).HasColumnType("decimal(5,2)");
                entity.Property(e => e.SuperficieCosechada).HasColumnType("decimal(10,2)");
                entity.Property(e => e.SuperficieCosechadaHa).HasColumnType("decimal(18,4)");

                // FK Unidades
                entity.HasOne(e => e.UnidadRendimiento)
                    .WithMany()
                    .HasForeignKey(e => e.IdUnidadRendimiento)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.IdUnidadRendimiento);

                entity.HasOne(e => e.UnidadSuperficieCosechada)
                    .WithMany()
                    .HasForeignKey(e => e.IdUnidadSuperficieCosechada)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.IdUnidadSuperficieCosechada);

                entity.Property(e => e.Costo).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoARS).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoUSD).HasColumnType("decimal(18,4)");

                entity.HasOne(c => c.Cultivo)
                    .WithMany()
                    .HasForeignKey(c => c.IdCultivo)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.Campania)
                    .WithMany()
                    .HasForeignKey(a => a.IdCampania)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.Lote)
                    .WithMany(l => l.Cosechas)
                    .HasForeignKey(a => a.IdLote)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(a => a.TipoActividad)
                    .WithMany()
                    .HasForeignKey(a => a.IdTipoActividad)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.Usuario)
                    .WithMany()
                    .HasForeignKey(a => a.IdUsuario);

                entity.HasOne(h => h.Moneda)
                    .WithMany()
                    .HasForeignKey(h => h.IdMoneda)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.CicloCultivo)
                    .WithMany(cc => cc.Cosechas)
                    .HasForeignKey(a => a.IdCicloCultivo)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<OtraLabor>(entity =>
            {
                entity.ToTable("OtrasLabores");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.IdLicencia);

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);


                entity.Property(e => e.Costo).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoARS).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoUSD).HasColumnType("decimal(18,4)");

                entity.HasOne(a => a.Lote)
                    .WithMany(l => l.OtrasLabores)
                    .HasForeignKey(a => a.IdLote)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(a => a.TipoActividad)
                    .WithMany()
                    .HasForeignKey(a => a.IdTipoActividad)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.Usuario)
                    .WithMany()
                    .HasForeignKey(a => a.IdUsuario)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.Campania)
                    .WithMany()
                    .HasForeignKey(a => a.IdCampania)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(h => h.Moneda)
                    .WithMany()
                    .HasForeignKey(h => h.IdMoneda)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.CicloCultivo)
                    .WithMany(cc => cc.OtrasLabores)
                    .HasForeignKey(a => a.IdCicloCultivo)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<Acopio>(entity =>
            {
                entity.ToTable("Acopios");
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.IdLicencia);

                entity.Property(e => e.TipoAcopio).IsRequired();
                entity.Property(e => e.Codigo).HasMaxLength(50);
                entity.Property(e => e.CantidadActualTn).HasColumnType("decimal(10,2)");
                entity.Property(e => e.CapacidadTotalTn).HasColumnType("decimal(10,2)");
                entity.Property(e => e.HumedadGrano).HasColumnType("decimal(5,2)");
                entity.Property(e => e.Estado).HasMaxLength(50);
                entity.Property(e => e.Ubicacion).HasMaxLength(200);
                entity.Property(e => e.Longitud).HasColumnType("decimal(10,2)");
                entity.Property(e => e.Diametro).HasColumnType("decimal(10,2)");
                entity.Property(e => e.TipoSilo).HasMaxLength(50);
                entity.Property(e => e.TemperaturaGrano).HasColumnType("decimal(5,2)");
                entity.Property(e => e.Empresa).HasMaxLength(150);
                entity.Property(e => e.NumeroContrato).HasMaxLength(50);
                entity.Property(e => e.TarifaAlmacenaje).HasColumnType("decimal(18,4)");
                entity.Property(e => e.Costo).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoARS).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoUSD).HasColumnType("decimal(18,4)");

                entity.HasOne(a => a.Cultivo)
                    .WithMany()
                    .HasForeignKey(a => a.IdCultivo)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.Lote)
                    .WithMany(l => l.Acopios)
                    .HasForeignKey(a => a.IdLote)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(a => a.TipoActividad)
                    .WithMany()
                    .HasForeignKey(a => a.IdTipoActividad)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.Usuario)
                    .WithMany()
                    .HasForeignKey(a => a.IdUsuario)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.Campania)
                    .WithMany()
                    .HasForeignKey(a => a.IdCampania)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(h => h.Moneda)
                    .WithMany()
                    .HasForeignKey(h => h.IdMoneda)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(a => a.CicloCultivo)
                    .WithMany(cc => cc.Acopios)
                    .HasForeignKey(a => a.IdCicloCultivo)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<Usuario>(entity =>
            {
                entity.ToTable("Usuarios");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Nombre).IsRequired().HasMaxLength(150);
                entity.Property(e => e.Email).IsRequired().HasMaxLength(256);
                entity.Property(e => e.PasswordHash).IsRequired();
                entity.Property(e => e.PasswordSalt).IsRequired();

                // El login resuelve por email: debe ser único globalmente, no
                // solo dentro de una licencia.
                entity.HasIndex(e => e.Email).IsUnique();
                entity.HasIndex(e => e.IdLicencia);
                entity.HasIndex(e => e.IdClienteAsesor).HasDatabaseName("IX_Usuarios_IdClienteAsesor");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne<ClienteAsesor>()
                    .WithMany()
                    .HasForeignKey(e => e.IdClienteAsesor)
                    .IsRequired(false)
                    .OnDelete(DeleteBehavior.NoAction);
            });

            modelBuilder.Entity<TokenUsuario>(entity =>
            {
                entity.ToTable("TokensUsuario");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Tipo).IsRequired().HasMaxLength(50);
                entity.Property(e => e.TokenHash).IsRequired().HasMaxLength(64);
                entity.Property(e => e.FechaCreacion).HasColumnType("datetime2");
                entity.Property(e => e.FechaExpiracion).HasColumnType("datetime2");
                entity.Property(e => e.FechaUso).HasColumnType("datetime2");

                entity.HasIndex(e => e.TokenHash).IsUnique();
                entity.HasIndex(e => e.IdUsuario);
                entity.HasIndex(e => e.IdLicencia);

                entity.HasOne(e => e.Usuario)
                    .WithMany()
                    .HasForeignKey(e => e.IdUsuario)
                    .OnDelete(DeleteBehavior.Cascade);

                // No Action evita múltiples rutas de cascada desde Licencias
                // (Licencia -> Usuarios -> TokensUsuario ya borra los tokens).
                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.NoAction);
            });

            modelBuilder.Entity<EmailEnviado>(entity =>
            {
                entity.ToTable("EmailEnviado");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).ValueGeneratedOnAdd();
                entity.Property(e => e.Fecha).HasColumnType("datetime2");
                entity.Property(e => e.Tipo).IsRequired().HasMaxLength(50);
                entity.Property(e => e.Destinatarios).IsRequired().HasMaxLength(500);
                entity.Property(e => e.Asunto).IsRequired().HasMaxLength(300);
                entity.Property(e => e.CuerpoHtml).IsRequired();
                entity.Property(e => e.Estado).IsRequired().HasMaxLength(20);
                entity.Property(e => e.Emisor).HasMaxLength(150);
                entity.Property(e => e.Referencia).HasMaxLength(100);

                entity.HasIndex(e => e.Fecha);
            });

            modelBuilder.Entity<TipoActividad>(entity =>
            {
                entity.ToTable("TiposActividad");
                entity.HasKey(e => e.Id);

            });

            modelBuilder.Entity<Licencia>(entity =>
            {
                entity.ToTable("Licencias");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.RazonSocial).HasMaxLength(200);
                entity.Property(e => e.NombreContacto).HasMaxLength(150);
                entity.Property(e => e.NumeroContacto).HasMaxLength(50);

                entity.HasOne(e => e.Plan)
                    .WithMany()
                    .HasForeignKey(e => e.IdPlan)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            modelBuilder.Entity<PlanLicencia>(entity =>
            {
                entity.ToTable("PlanesLicencia");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Codigo).IsRequired().HasMaxLength(40);
                entity.Property(e => e.Nombre).IsRequired().HasMaxLength(100);
                entity.Property(e => e.Descripcion).HasMaxLength(500);
                entity.Property(e => e.PrecioMensual).HasColumnType("decimal(18,2)");
                entity.Property(e => e.MaxHectareas).HasColumnType("decimal(10,2)");
                entity.Property(e => e.MercadoPagoPreapprovalPlanId).HasMaxLength(100);

                entity.HasIndex(e => e.Codigo)
                    .IsUnique()
                    .HasDatabaseName("UX_PlanesLicencia_Codigo");
            });

            modelBuilder.Entity<SuscripcionMercadoPago>(entity =>
            {
                entity.ToTable("SuscripcionesMercadoPago");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.PreapprovalId).IsRequired().HasMaxLength(100);
                entity.Property(e => e.PreapprovalPlanId).HasMaxLength(100);
                entity.Property(e => e.ExternalReference).IsRequired().HasMaxLength(150);
                entity.Property(e => e.Estado).IsRequired().HasMaxLength(30);
                entity.Property(e => e.Monto).HasColumnType("decimal(18,2)");
                entity.Property(e => e.Moneda).IsRequired().HasMaxLength(3);
                entity.Property(e => e.PayerEmail).HasMaxLength(256);
                entity.Property(e => e.Motivo).HasMaxLength(300);

                entity.HasIndex(e => e.PreapprovalId)
                    .IsUnique()
                    .HasDatabaseName("UX_SuscripcionesMercadoPago_PreapprovalId");
                entity.HasIndex(e => e.ExternalReference)
                    .IsUnique()
                    .HasDatabaseName("UX_SuscripcionesMercadoPago_ExternalReference");
                entity.HasIndex(e => e.IdLicencia)
                    .HasDatabaseName("IX_SuscripcionesMercadoPago_IdLicencia");
                entity.HasIndex(e => new { e.IdLicencia, e.Estado })
                    .HasDatabaseName("IX_SuscripcionesMercadoPago_IdLicencia_Estado");

                entity.HasOne(e => e.Plan)
                    .WithMany()
                    .HasForeignKey(e => e.IdPlan)
                    .OnDelete(DeleteBehavior.SetNull);

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<PagoSuscripcion>(entity =>
            {
                entity.ToTable("PagosSuscripcion");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.PreapprovalId).HasMaxLength(100);
                entity.Property(e => e.MpPaymentId).IsRequired().HasMaxLength(100);
                entity.Property(e => e.ExternalReference).HasMaxLength(150);
                entity.Property(e => e.Estado).IsRequired().HasMaxLength(30);
                entity.Property(e => e.Importe).HasColumnType("decimal(18,2)");
                entity.Property(e => e.Neto).HasColumnType("decimal(18,2)");
                entity.Property(e => e.Comision).HasColumnType("decimal(18,2)");
                entity.Property(e => e.Moneda).IsRequired().HasMaxLength(3);
                entity.Property(e => e.Motivo).HasMaxLength(300);

                entity.HasIndex(e => e.MpPaymentId)
                    .IsUnique()
                    .HasDatabaseName("UX_PagosSuscripcion_MpPaymentId");
                entity.HasIndex(e => e.IdLicencia)
                    .HasDatabaseName("IX_PagosSuscripcion_IdLicencia");
                entity.HasIndex(e => e.IdSuscripcion)
                    .HasDatabaseName("IX_PagosSuscripcion_IdSuscripcion");

                entity.HasOne(e => e.Suscripcion)
                    .WithMany()
                    .HasForeignKey(e => e.IdSuscripcion)
                    .OnDelete(DeleteBehavior.NoAction);

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<EventoWebhookMercadoPago>(entity =>
            {
                entity.ToTable("EventosWebhookMercadoPago");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.EventKey).IsRequired().HasMaxLength(128);
                entity.Property(e => e.Tipo).IsRequired().HasMaxLength(60);
                entity.Property(e => e.ResourceId).HasMaxLength(100);
                entity.Property(e => e.Error).HasMaxLength(500);

                entity.HasIndex(e => e.EventKey)
                    .IsUnique()
                    .HasDatabaseName("UX_EventosWebhookMercadoPago_EventKey");
            });

            modelBuilder.Entity<Moneda>(entity =>
            {
                entity.ToTable("Monedas");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Codigo).IsRequired().HasMaxLength(10);
                entity.Property(e => e.Nombre).IsRequired().HasMaxLength(100);
                entity.Property(e => e.TipoCambioReferencia).HasColumnType("decimal(18,4)");
            });

            modelBuilder.Entity<PagoLicencia>(entity =>
            {
                entity.ToTable("PagoLicencias");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Precio).HasColumnType("decimal(18,2)");
                entity.Property(e => e.Fecha).HasColumnType("datetime2");
                entity.HasIndex(e => e.IdLicencia);

                entity.HasOne(p => p.Licencia)
                    .WithMany(l => l.PagoLicencias)
                    .HasForeignKey(p => p.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<ReporteCierreCampania>(entity =>
            {
                entity.ToTable("ReporteCierreCampania");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.AnalisisSueloArs).HasColumnType("decimal(18,4)");
                entity.Property(e => e.AnalisisSueloUsd).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoCosechasArs).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoCosechasUsd).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoFertilizantesArs).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoFertilizantesUsd).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoMonitoreosArs).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoMonitoreosUsd).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoOtrasLaboresArs).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoOtrasLaboresUsd).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoAcopiosArs).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoAcopiosUsd).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoPorHaArs).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoPorToneladaArs).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoPulverizacionesArs).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoPulverizacionesUsd).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoRiegosArs).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoRiegosUsd).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoSiembrasArs).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoSiembrasUsd).HasColumnType("decimal(18,4)");
                entity.Property(e => e.LluviaAcumuladaTotal).HasColumnType("decimal(18,2)");
                entity.Property(e => e.RendimientoPromedioHa).HasColumnType("decimal(18,2)");
                entity.Property(e => e.SuperficieTotalHa).HasColumnType("decimal(18,2)");
                entity.Property(e => e.ToneladasProducidas).HasColumnType("decimal(18,2)");
                entity.Property(e => e.CostoPorHaUsd).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoPorToneladaUsd).HasColumnType("decimal(18,4)");
                entity.Property(e => e.GastosTotalesArs).HasColumnType("decimal(18,4)");
                entity.Property(e => e.GastosTotalesUsd).HasColumnType("decimal(18,4)");
                entity.Property(e => e.MargenBrutoARS).HasColumnType("decimal(18,2)");
                entity.Property(e => e.MargenBrutoUSD).HasColumnType("decimal(18,2)");
                entity.Property(e => e.RentabilidadProyectada).HasColumnType("decimal(18,2)");
                entity.Property(e => e.MensajeMargen).HasMaxLength(300);

                entity.HasOne(rc => rc.Campania)
                    .WithOne(c => c.ReporteCierreCampania)
                    .HasForeignKey<ReporteCierreCampania>(rc => rc.IdCampania)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(rc => rc.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // ===============================
            // Configuración de Unidades de Medida
            // ===============================
            modelBuilder.Entity<UnidadMedida>(entity =>
            {
                entity.ToTable("UnidadesMedida");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Nombre).IsRequired().HasMaxLength(100);
                entity.Property(e => e.Sigla).IsRequired().HasMaxLength(20);
                entity.Property(e => e.Categoria)
                    .HasConversion<int>()
                    .HasColumnType("int");
                entity.Property(e => e.DimensionBase)
                    .HasConversion<int>()
                    .HasColumnType("int");
                entity.Property(e => e.FactorConversion)
                    .HasColumnType("decimal(18,6)")
                    .IsRequired();
                entity.Property(e => e.Orden).HasColumnType("int");
                entity.Property(e => e.Activo).HasDefaultValue(true);

                entity.HasIndex(e => e.Categoria);
                entity.HasIndex(e => e.DimensionBase);
                entity.HasIndex(e => e.Sigla).IsUnique().HasFilter("[Activo] = 1");
            });

            modelBuilder.Entity<CampoLaborUnidad>(entity =>
            {
                entity.ToTable("CamposLaborUnidad");
                entity.HasKey(e => e.Id);

                entity.Property(e => e.NombreCampo).IsRequired().HasMaxLength(100);
                entity.Property(e => e.NombrePropiedad).IsRequired().HasMaxLength(100);
                entity.Property(e => e.Etiqueta).IsRequired().HasMaxLength(150);
                entity.Property(e => e.Requerido).HasDefaultValue(false);

                entity.HasOne(e => e.TipoActividad)
                    .WithMany()
                    .HasForeignKey(e => e.IdTipoActividad)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasIndex(e => e.IdTipoActividad);
            });

            modelBuilder.Entity<CampoLaborUnidadPermitida>(entity =>
            {
                entity.ToTable("CamposLaborUnidadPermitida");
                entity.HasKey(e => e.Id);

                entity.HasOne(e => e.CampoLaborUnidad)
                    .WithMany(c => c.UnidadesPermitidas)
                    .HasForeignKey(e => e.IdCampoLaborUnidad)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.UnidadMedida)
                    .WithMany()
                    .HasForeignKey(e => e.IdUnidadMedida)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasIndex(e => e.IdCampoLaborUnidad);
                entity.HasIndex(e => e.IdUnidadMedida);
            });

            modelBuilder.Entity<Gasto>(entity =>
            {
                entity.ToTable("Gastos");

                // Llave primaria
                entity.HasKey(e => e.Id);

               
                entity.Property(e => e.Costo)
                    .HasColumnType("decimal(18,2)");

                entity.Property(e => e.CostoARS)
                    .HasColumnType("decimal(18,2)");

                entity.Property(e => e.CostoUSD)
                    .HasColumnType("decimal(18,2)");

                // Relaciones
                entity.HasOne(e => e.Moneda)
                    .WithMany()
                    .HasForeignKey(e => e.IdMoneda)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.Campania)
                    .WithMany(_=>_.Gastos)
                    .HasForeignKey(e => e.IdCampania)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<PrecioGrano>(entity =>
            {
                entity.ToTable("PreciosGrano");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.PrecioTonelada).HasColumnType("decimal(18,2)");
                entity.Property(e => e.PrecioToneladaARS).HasColumnType("decimal(18,2)");
                entity.Property(e => e.PrecioToneladaUSD).HasColumnType("decimal(18,2)");
                entity.Property(e => e.FechaVigencia).HasColumnType("date");

                entity.HasIndex(e => e.IdLicencia);
                entity.HasIndex(e => new { e.IdLicencia, e.IdCampania });
                entity.HasIndex(e => new { e.IdLicencia, e.IdCampania, e.IdCultivo })
                    .IsUnique()
                    .HasDatabaseName("UX_PreciosGrano_IdLicencia_IdCampania_IdCultivo");

                entity.HasOne(e => e.Moneda)
                    .WithMany()
                    .HasForeignKey(e => e.IdMoneda)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.Campania)
                    .WithMany()
                    .HasForeignKey(e => e.IdCampania)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.Cultivo)
                    .WithMany()
                    .HasForeignKey(e => e.IdCultivo)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<OperacionIdempotente>(entity =>
            {
                entity.ToTable("OperacionesIdempotentes");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.ClaveIdempotencia).IsRequired().HasMaxLength(64);
                entity.Property(e => e.Tipo).IsRequired().HasMaxLength(20);
                entity.Property(e => e.Fecha).HasColumnType("datetime");

                entity.HasIndex(e => e.IdLicencia)
                    .HasDatabaseName("IX_OperacionesIdempotentes_IdLicencia");
                entity.HasIndex(e => new { e.IdLicencia, e.Tipo, e.ClaveIdempotencia })
                    .IsUnique()
                    .HasDatabaseName("UX_OperacionesIdempotentes_IdLicencia_Tipo_ClaveIdempotencia");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<MarcaAsesor>(entity =>
            {
                entity.ToTable("MarcasAsesor");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.NombreComercial).IsRequired().HasMaxLength(150);
                entity.Property(e => e.EmailContacto).HasMaxLength(256);
                entity.Property(e => e.TelefonoContacto).HasMaxLength(50);
                entity.Property(e => e.LogoContentType).HasMaxLength(50);
                entity.Property(e => e.LogoVersion).HasMaxLength(64);
                entity.Property(e => e.LogoContenido).HasColumnType("varbinary(max)");

                entity.HasIndex(e => e.IdLicencia)
                    .IsUnique()
                    .HasDatabaseName("UX_MarcasAsesor_IdLicencia");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<ReporteCompartido>(entity =>
            {
                entity.ToTable("ReportesCompartidos");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TokenHash).IsRequired().HasMaxLength(64);
                entity.Property(e => e.FechaCreacion).HasColumnType("datetime2");
                entity.Property(e => e.FechaExpiracion).HasColumnType("datetime2");
                entity.Property(e => e.FechaRevocacion).HasColumnType("datetime2");
                entity.Property(e => e.Revocado).HasDefaultValue(false);

                entity.HasIndex(e => e.TokenHash)
                    .IsUnique()
                    .HasDatabaseName("UX_ReportesCompartidos_TokenHash");
                entity.HasIndex(e => e.IdLicencia)
                    .HasDatabaseName("IX_ReportesCompartidos_IdLicencia");
                entity.HasIndex(e => new { e.IdLicencia, e.IdCampania })
                    .HasDatabaseName("IX_ReportesCompartidos_IdLicencia_IdCampania");

                entity.HasOne(e => e.Campania)
                    .WithMany()
                    .HasForeignKey(e => e.IdCampania)
                    .OnDelete(DeleteBehavior.NoAction);

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // ===============================
            // Configuración de Índices Satelitales
            // ===============================
            modelBuilder.Entity<IndiceSatelital>(entity =>
            {
                entity.ToTable("IndicesSatelitales");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.FechaCaptura).HasColumnType("date");
                entity.Property(e => e.Fuente).HasMaxLength(50).HasDefaultValue("Sentinel-2");
                entity.Property(e => e.ResolucionMts).HasDefaultValue(10);
                entity.Property(e => e.CloudCover).HasColumnType("decimal(5,2)");
                entity.Property(e => e.NDVI).HasColumnType("decimal(5,3)");
                entity.Property(e => e.NDWI).HasColumnType("decimal(5,3)");
                entity.Property(e => e.EVI).HasColumnType("decimal(5,3)");
                entity.Property(e => e.NDRE).HasColumnType("decimal(5,3)");
                entity.Property(e => e.SAVI).HasColumnType("decimal(5,3)");
                entity.Property(e => e.GNDVI).HasColumnType("decimal(5,3)");
                entity.Property(e => e.EsValido).HasDefaultValue(true);

                entity.HasIndex(e => new { e.IdLote, e.FechaCaptura });
                entity.HasIndex(e => e.IdLicencia);
                entity.HasIndex(e => e.FechaCaptura);

                entity.HasOne<Lote>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLote)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<LoteGeometria>(entity =>
            {
                entity.ToTable("LotesGeometria");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.GeometriaOriginal).HasColumnType("nvarchar(max)");
                entity.Property(e => e.GeometriaSimplificada).HasColumnType("nvarchar(max)");
                entity.Property(e => e.ToleranciaSimplificacion).HasColumnType("decimal(10,6)");
                entity.Property(e => e.AreaHa).HasColumnType("decimal(10,4)");
                entity.Property(e => e.CentroLat).HasColumnType("decimal(10,7)");
                entity.Property(e => e.CentroLng).HasColumnType("decimal(10,7)");
                entity.Property(e => e.BoundsJson).HasMaxLength(500);

                entity.HasIndex(e => e.IdLote);
                entity.HasIndex(e => e.IdLicencia);

                entity.HasOne<Lote>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLote)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<LogConsultaSatelital>(entity =>
            {
                entity.ToTable("LogsConsultasSatelitales");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TipoConsulta).HasMaxLength(50).IsRequired();
                entity.Property(e => e.IndiceSolicitado).HasMaxLength(50).IsRequired();
                entity.Property(e => e.ErrorMessage).HasMaxLength(500);
                entity.Property(e => e.CostoEstimado).HasColumnType("decimal(10,8)");

                entity.HasIndex(e => e.FechaConsulta);
                entity.HasIndex(e => e.IdLote);
                entity.HasIndex(e => e.TipoConsulta);
                entity.HasIndex(e => e.IdLicencia);

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // LaborDTO - used by SqlQueryRaw<LaborDTO> in ActividadService
            modelBuilder.Entity<LaborDTO>(entity =>
            {
                entity.HasNoKey();
                entity.Property(e => e.Costo).HasPrecision(18, 4);
                entity.Property(e => e.CostoARS).HasPrecision(18, 4);
                entity.Property(e => e.CostoUSD).HasPrecision(18, 4);
            });

            modelBuilder.Entity<Deposito>(entity =>
            {
                entity.ToTable("Depositos");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Nombre).IsRequired().HasMaxLength(150);
                entity.Property(e => e.Direccion).HasMaxLength(250);
                entity.Property(e => e.Observacion).HasMaxLength(500);
                entity.Property(e => e.Activo).HasDefaultValue(true);
                entity.HasIndex(e => e.IdLicencia).HasDatabaseName("IX_Depositos_IdLicencia");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<Producto>(entity =>
            {
                entity.ToTable("Productos");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Nombre).IsRequired().HasMaxLength(150);
                entity.Property(e => e.Tipo).HasConversion<int>().HasColumnType("int");
                entity.Property(e => e.StockMinimo).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoReferencia).HasColumnType("decimal(18,4)");
                entity.Property(e => e.Observacion).HasMaxLength(500);
                entity.Property(e => e.Activo).HasDefaultValue(true);
                entity.HasIndex(e => e.IdLicencia).HasDatabaseName("IX_Productos_IdLicencia");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.UnidadMedida)
                    .WithMany()
                    .HasForeignKey(e => e.IdUnidadMedida)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.Catalogo)
                    .WithMany()
                    .HasForeignKey(e => e.IdCatalogo)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<StockProductoDeposito>(entity =>
            {
                entity.ToTable("StockProductoDeposito");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Cantidad).HasColumnType("decimal(18,4)");
                entity.HasIndex(e => e.IdLicencia).HasDatabaseName("IX_StockProductoDeposito_IdLicencia");
                entity.HasIndex(e => new { e.IdLicencia, e.IdProducto, e.IdDeposito })
                    .IsUnique()
                    .HasDatabaseName("UX_StockProductoDeposito_IdLicencia_IdProducto_IdDeposito");
                entity.HasIndex(e => e.IdProducto).HasDatabaseName("IX_StockProductoDeposito_IdProducto");
                entity.HasIndex(e => e.IdDeposito).HasDatabaseName("IX_StockProductoDeposito_IdDeposito");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.Producto)
                    .WithMany()
                    .HasForeignKey(e => e.IdProducto)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.Deposito)
                    .WithMany()
                    .HasForeignKey(e => e.IdDeposito)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<MovimientoStock>(entity =>
            {
                entity.ToTable("MovimientosStock");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Tipo).HasConversion<int>().HasColumnType("int");
                entity.Property(e => e.Cantidad).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoUnitario).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CostoTotal).HasColumnType("decimal(18,4)");
                entity.Property(e => e.Fecha).HasColumnType("date");
                entity.Property(e => e.Observacion).HasMaxLength(500);
                entity.HasIndex(e => e.IdLicencia).HasDatabaseName("IX_MovimientosStock_IdLicencia");
                entity.HasIndex(e => new { e.IdLicencia, e.IdCampania }).HasDatabaseName("IX_MovimientosStock_IdLicencia_IdCampania");
                entity.HasIndex(e => new { e.IdProducto, e.IdDeposito }).HasDatabaseName("IX_MovimientosStock_IdProducto_IdDeposito");
                entity.HasIndex(e => e.IdLabor).HasDatabaseName("IX_MovimientosStock_IdLabor");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.Producto)
                    .WithMany()
                    .HasForeignKey(e => e.IdProducto)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.Deposito)
                    .WithMany()
                    .HasForeignKey(e => e.IdDeposito)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.Moneda)
                    .WithMany()
                    .HasForeignKey(e => e.IdMoneda)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.Campania)
                    .WithMany()
                    .HasForeignKey(e => e.IdCampania)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<CompraProducto>(entity =>
            {
                entity.ToTable("ComprasProducto");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Fecha).HasColumnType("date");
                entity.Property(e => e.Proveedor).HasMaxLength(200);
                entity.Property(e => e.NumeroComprobante).HasMaxLength(100);
                entity.Property(e => e.Observacion).HasMaxLength(500);
                entity.Property(e => e.Total).HasColumnType("decimal(18,4)");
                entity.Property(e => e.TotalARS).HasColumnType("decimal(18,4)");
                entity.Property(e => e.TotalUSD).HasColumnType("decimal(18,4)");
                entity.HasIndex(e => e.IdLicencia).HasDatabaseName("IX_ComprasProducto_IdLicencia");
                entity.HasIndex(e => new { e.IdLicencia, e.IdCampania }).HasDatabaseName("IX_ComprasProducto_IdLicencia_IdCampania");
                entity.HasIndex(e => e.IdGasto).HasDatabaseName("IX_ComprasProducto_IdGasto");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.Deposito)
                    .WithMany()
                    .HasForeignKey(e => e.IdDeposito)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.Moneda)
                    .WithMany()
                    .HasForeignKey(e => e.IdMoneda)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.Campania)
                    .WithMany()
                    .HasForeignKey(e => e.IdCampania)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.Gasto)
                    .WithMany()
                    .HasForeignKey(e => e.IdGasto)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasMany(e => e.Detalles)
                    .WithOne(d => d.CompraProducto)
                    .HasForeignKey(d => d.IdCompraProducto)
                    .OnDelete(DeleteBehavior.NoAction);
            });

            modelBuilder.Entity<CompraProductoDetalle>(entity =>
            {
                entity.ToTable("CompraProductoDetalle");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Cantidad).HasColumnType("decimal(18,4)");
                entity.Property(e => e.PrecioUnitario).HasColumnType("decimal(18,4)");
                entity.Property(e => e.Subtotal).HasColumnType("decimal(18,4)");
                entity.HasIndex(e => e.IdLicencia).HasDatabaseName("IX_CompraProductoDetalle_IdLicencia");
                entity.HasIndex(e => e.IdCompraProducto).HasDatabaseName("IX_CompraProductoDetalle_IdCompraProducto");
                entity.HasIndex(e => e.IdProducto).HasDatabaseName("IX_CompraProductoDetalle_IdProducto");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.Producto)
                    .WithMany()
                    .HasForeignKey(e => e.IdProducto)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<VentaGrano>(entity =>
            {
                entity.ToTable("VentasGrano");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Fecha).HasColumnType("date");
                entity.Property(e => e.Unidad).HasConversion<int>().HasColumnType("int");
                entity.Property(e => e.Cantidad).HasColumnType("decimal(18,4)");
                entity.Property(e => e.CantidadToneladas).HasColumnType("decimal(18,4)");
                entity.Property(e => e.PrecioTonelada).HasColumnType("decimal(18,4)");
                entity.Property(e => e.TipoCambio).HasColumnType("decimal(18,4)");
                entity.Property(e => e.PrecioToneladaARS).HasColumnType("decimal(18,4)");
                entity.Property(e => e.PrecioToneladaUSD).HasColumnType("decimal(18,4)");
                entity.Property(e => e.TotalARS).HasColumnType("decimal(18,2)");
                entity.Property(e => e.TotalUSD).HasColumnType("decimal(18,2)");
                entity.Property(e => e.Comprador).HasMaxLength(200);
                entity.Property(e => e.Observacion).HasMaxLength(500);
                entity.Property(e => e.MotivoAnulacion).HasMaxLength(300);
                entity.HasIndex(e => e.IdLicencia).HasDatabaseName("IX_VentasGrano_IdLicencia");
                entity.HasIndex(e => new { e.IdLicencia, e.IdCampania }).HasDatabaseName("IX_VentasGrano_IdLicencia_IdCampania");
                entity.HasIndex(e => e.IdCultivo).HasDatabaseName("IX_VentasGrano_IdCultivo");
                entity.HasIndex(e => e.IdLote).HasDatabaseName("IX_VentasGrano_IdLote");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.Campania)
                    .WithMany()
                    .HasForeignKey(e => e.IdCampania)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.Cultivo)
                    .WithMany()
                    .HasForeignKey(e => e.IdCultivo)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.Lote)
                    .WithMany()
                    .HasForeignKey(e => e.IdLote)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.Moneda)
                    .WithMany()
                    .HasForeignKey(e => e.IdMoneda)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<PrecioMercadoGrano>(entity =>
            {
                entity.ToTable("PreciosMercadoGrano");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Fecha).HasColumnType("date");
                entity.Property(e => e.Cultivo).IsRequired().HasMaxLength(50);
                entity.Property(e => e.Plaza).IsRequired().HasMaxLength(50);
                entity.Property(e => e.Fuente).IsRequired().HasMaxLength(50);
                entity.Property(e => e.FuentePrecios).HasMaxLength(150);
                entity.Property(e => e.PrecioARS).HasColumnType("decimal(18,4)");
                entity.Property(e => e.PrecioUSD).HasColumnType("decimal(18,4)");
                entity.Property(e => e.VariacionPct).HasColumnType("decimal(18,4)");
                entity.Property(e => e.TipoCambio).HasColumnType("decimal(18,4)");
                entity.HasIndex(e => new { e.Fecha, e.Cultivo, e.Plaza, e.Fuente })
                    .IsUnique()
                    .HasDatabaseName("UX_PreciosMercadoGrano_Fecha_Cultivo_Plaza_Fuente");
                entity.HasIndex(e => new { e.Cultivo, e.Plaza })
                    .HasDatabaseName("IX_PreciosMercadoGrano_Cultivo_Plaza");
            });

            modelBuilder.Entity<EnlacePortalPublico>(entity =>
            {
                entity.ToTable("EnlacesPortalPublico");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TokenHash).IsRequired().HasMaxLength(64);
                entity.Property(e => e.FechaCreacion).HasColumnType("datetime");
                entity.Property(e => e.FechaExpiracion).HasColumnType("datetime");
                entity.Property(e => e.FechaRevocacion).HasColumnType("datetime");
                entity.Property(e => e.UltimoAcceso).HasColumnType("datetime");
                entity.HasIndex(e => e.TokenHash)
                    .IsUnique()
                    .HasDatabaseName("UX_EnlacesPortalPublico_TokenHash");
                entity.HasIndex(e => e.IdLicencia).HasDatabaseName("IX_EnlacesPortalPublico_IdLicencia");
                entity.HasIndex(e => new { e.IdLicencia, e.IdCampania }).HasDatabaseName("IX_EnlacesPortalPublico_IdLicencia_IdCampania");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.Campania)
                    .WithMany()
                    .HasForeignKey(e => e.IdCampania)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.Campo)
                    .WithMany()
                    .HasForeignKey(e => e.IdCampo)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<NotaLicencia>(entity =>
            {
                entity.ToTable("NotasLicencia");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Contenido).IsRequired().HasMaxLength(2000);
                entity.HasIndex(e => e.IdLicencia).HasDatabaseName("IX_NotasLicencia_IdLicencia");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<AuditoriaAdmin>(entity =>
            {
                entity.ToTable("AuditoriaAdmin");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Accion).IsRequired().HasMaxLength(100);
                entity.Property(e => e.Detalle).HasMaxLength(2000);
                entity.Property(e => e.Usuario).HasMaxLength(150);
                entity.Property(e => e.Fecha).HasColumnType("datetime");
                entity.HasIndex(e => e.IdLicenciaAfectada).HasDatabaseName("IX_AuditoriaAdmin_IdLicenciaAfectada");
                entity.HasIndex(e => e.Fecha).HasDatabaseName("IX_AuditoriaAdmin_Fecha");
            });

            ConfigurarFase2(modelBuilder);
            ConfigurarFiltrosDeTenant(modelBuilder);
        }

        partial void ConfigurarFase2(ModelBuilder modelBuilder);

        /// <summary>
        /// Aplica el filtro global de licencia a toda entidad multi-tenant.
        /// El filtro es fail-closed: sin tenant activo y fuera de scope de
        /// sistema, no devuelve filas.
        /// </summary>
        private void ConfigurarFiltrosDeTenant(ModelBuilder modelBuilder)
        {
            foreach (var entityType in modelBuilder.Model.GetEntityTypes())
            {
                if (entityType.FindPrimaryKey() == null)
                    continue;

                var clrType = entityType.ClrType;

                if (typeof(ITenantEntity).IsAssignableFrom(clrType))
                {
                    InvocarFiltroDeTenant(nameof(AplicarFiltroEstricto), modelBuilder, clrType);
                }
                else if (typeof(IOptionalTenantEntity).IsAssignableFrom(clrType))
                {
                    InvocarFiltroDeTenant(nameof(AplicarFiltroOpcional), modelBuilder, clrType);
                }
                else if (typeof(ILicenciaVisibility).IsAssignableFrom(clrType))
                {
                    InvocarFiltroDeTenant(nameof(AplicarFiltroVisibilidad), modelBuilder, clrType);
                }
            }
        }

        private void InvocarFiltroDeTenant(string nombreMetodo, ModelBuilder modelBuilder, Type clrType)
        {
            var metodo = typeof(AppDbContext)
                .GetMethod(nombreMetodo, BindingFlags.Instance | BindingFlags.NonPublic)!
                .MakeGenericMethod(clrType);

            metodo.Invoke(this, new object[] { modelBuilder });
        }

        // Los filtros se escriben como lambdas de C# (no como árboles armados a
        // mano) para que EF Core reescriba las referencias al contexto que
        // ejecuta la consulta. Con Expression.Constant(this) el modelo cacheado
        // queda pegado a la primera instancia y filtra por el tenant equivocado.
        private void AplicarFiltroEstricto<TEntity>(ModelBuilder modelBuilder) where TEntity : class
        {
            modelBuilder.Entity<TEntity>().HasQueryFilter("TenantFilter", e =>
                FilterScope.EsScopeSistema
                || (FilterScope.IdLicencia.HasValue
                    && EF.Property<int?>(e, "IdLicencia") == FilterScope.IdLicencia));
        }

        private void AplicarFiltroOpcional<TEntity>(ModelBuilder modelBuilder) where TEntity : class
        {
            modelBuilder.Entity<TEntity>().HasQueryFilter("TenantFilter", e =>
                FilterScope.EsScopeSistema
                || (FilterScope.IdLicencia.HasValue
                    && (EF.Property<int?>(e, "IdLicencia") == null
                        || EF.Property<int?>(e, "IdLicencia") == FilterScope.IdLicencia)));
        }

        private void AplicarFiltroVisibilidad<TEntity>(ModelBuilder modelBuilder) where TEntity : class
        {
            modelBuilder.Entity<TEntity>().HasQueryFilter("TenantFilter", e =>
                FilterScope.EsScopeSistema
                || (FilterScope.IdLicencia.HasValue
                    && EF.Property<int>(e, "IdLicencia") == FilterScope.IdLicencia));
        }

        public override int SaveChanges()
        {
            return SaveChanges(acceptAllChangesOnSuccess: true);
        }

        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            PrepararCambios();
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            return SaveChangesAsync(acceptAllChangesOnSuccess: true, cancellationToken);
        }

        public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        {
            PrepararCambios();
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        private void PrepararCambios()
        {
            AplicarAuditoria();
            GuardarTenantEnEscritura();
        }

        private void AplicarAuditoria()
        {
            var ahora = TimeHelper.GetArgentinaTime();
            var usuario = _tenantAccessor.Current?.UserName ?? string.Empty;

            foreach (var entry in ChangeTracker.Entries<EntityBase>())
            {
                switch (entry.State)
                {
                    case EntityState.Added:
                        if (IsSystemScope)
                        {
                            // Seeds y jobs pueden fijar una auditoría histórica
                            // explícita; solo se completan los valores faltantes.
                            if (entry.Entity.RegistrationDate == null)
                                entry.Entity.RegistrationDate = ahora;
                            if (string.IsNullOrEmpty(entry.Entity.RegistrationUser))
                                entry.Entity.RegistrationUser = usuario;
                        }
                        else
                        {
                            // En un request normal la auditoría es del servidor:
                            // se sobrescribe siempre, incluso si el payload trae
                            // valores (mass assignment de auditoría).
                            entry.Entity.RegistrationDate = ahora;
                            entry.Entity.RegistrationUser = usuario;
                            entry.Entity.ModificationDate = null;
                            entry.Entity.ModificationUser = null;
                        }
                        break;
                    case EntityState.Modified:
                        if (IsSystemScope)
                        {
                            if (entry.Entity.ModificationDate == null)
                                entry.Entity.ModificationDate = ahora;
                            if (string.IsNullOrEmpty(entry.Entity.ModificationUser))
                                entry.Entity.ModificationUser = usuario;
                        }
                        else
                        {
                            entry.Entity.ModificationDate = ahora;
                            entry.Entity.ModificationUser = usuario;
                        }
                        break;
                }
            }
        }

        /// <summary>
        /// Impide crear, modificar o eliminar filas de otra licencia. En altas
        /// completa la licencia faltante con la del scope activo. Se salta
        /// únicamente dentro de un scope de sistema explícito.
        /// </summary>
        private void GuardarTenantEnEscritura()
        {
            // El scope de sistema es la vía explícita para administración y
            // jobs. El SuperAdmin puede operar cross-tenant por diseño, pero
            // cuando simula una licencia debe completar el tenant de las altas
            // que el DTO dejó en null; si no, SQL Server rechaza el NOT NULL.
            if (IsSystemScope || EsSuperAdmin)
            {
                if (EsSuperAdmin && HasTenantScope)
                {
                    foreach (var entry in ChangeTracker.Entries()
                                 .Where(e => e.State == EntityState.Added))
                    {
                        if (entry.Entity is not ITenantEntity
                            && entry.Entity is not IOptionalTenantEntity
                            && entry.Entity is not ILicenciaVisibility)
                        {
                            continue;
                        }

                        var propiedad = entry.Metadata.FindProperty(nameof(ITenantEntity.IdLicencia));
                        if (propiedad != null && entry.CurrentValues[propiedad] == null)
                            entry.CurrentValues[propiedad] = CurrentLicencia;
                    }
                }

                return;
            }

            var tieneScope = HasTenantScope;

            foreach (var entry in ChangeTracker.Entries())
            {
                // Solo las entidades que realmente se van a escribir deben pasar
                // por el write guard. Una entidad de tenant trackeada como Unchanged
                // (por ejemplo, tras un alta ya confirmada) no debe bloquear el
                // SaveChanges posterior de una entidad global como EmailEnviado
                // cuando el system scope ya se cerró.
                if (entry.State == EntityState.Unchanged)
                    continue;

                var esEstricta = entry.Entity is ITenantEntity;
                var esOpcional = !esEstricta && entry.Entity is IOptionalTenantEntity;
                var esVisibilidad = entry.Entity is ILicenciaVisibility;

                if (!esEstricta && !esOpcional && !esVisibilidad)
                    continue;

                // Fail-closed: fuera de un scope de sistema, una escritura sin
                // licencia activa no puede tocar datos de tenant (incluidos los
                // globales, que solo administra el scope de sistema).
                if (!tieneScope)
                {
                    throw new TenantViolationException(
                        $"{entry.Metadata.Name}: no hay una licencia activa para escribir.");
                }

                var property = entry.Metadata.FindProperty(nameof(ITenantEntity.IdLicencia));
                if (property == null)
                    continue;

                var actual = entry.CurrentValues[property];
                var original = entry.OriginalValues[property];

                switch (entry.State)
                {
                    case EntityState.Added:
                        if (esEstricta || esVisibilidad)
                        {
                            if (actual == null)
                            {
                                entry.CurrentValues[property] = CurrentLicencia;
                            }
                            else if (!Equals(actual, CurrentLicencia))
                            {
                                throw new TenantViolationException(
                                    $"{entry.Metadata.Name}: IdLicencia {actual} no coincide con la licencia activa {CurrentLicencia}.");
                            }
                        }
                        else
                        {
                            // Una licencia no crea registros globales (visibles
                            // para todos): si no indica licencia, se le asigna
                            // la propia. Los globales solo nacen en system scope.
                            if (actual == null)
                            {
                                entry.CurrentValues[property] = CurrentLicencia;
                            }
                            else if (!Equals(actual, CurrentLicencia))
                            {
                                throw new TenantViolationException(
                                    $"{entry.Metadata.Name}: intento de crear un registro para otra licencia.");
                            }
                        }
                        break;

                    case EntityState.Modified:
                    case EntityState.Deleted:
                        if (original == null)
                        {
                            // Los registros globales solo los administra el
                            // scope de sistema (consola de administración).
                            throw new TenantViolationException(
                                $"{entry.Metadata.Name}: un usuario de licencia no puede modificar ni eliminar registros globales.");
                        }

                        if (!Equals(original, CurrentLicencia))
                        {
                            throw new TenantViolationException(
                                $"{entry.Metadata.Name}: intento de modificar/eliminar un registro de otra licencia.");
                        }

                        if (entry.State == EntityState.Modified)
                            entry.CurrentValues[property] = original; // nunca cambiarla
                        break;
                }
            }
        }
    }
}
