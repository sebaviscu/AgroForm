using AgroForm.Model;
using Microsoft.EntityFrameworkCore;

namespace AgroForm.Data.DBContext
{
    public partial class AppDbContext
    {
        // Fase 2: captura conversacional, alertas/push, órdenes de trabajo,
        // documentos extraídos, importación de mapas y cartera de asesores.
        public DbSet<VinculoWhatsApp> VinculosWhatsApp { get; set; } = null!;
        public DbSet<CapturaEntrante> CapturasEntrantes { get; set; } = null!;
        public DbSet<ConsumoServicio> ConsumosServicio { get; set; } = null!;
        public DbSet<ReglaAlerta> ReglasAlerta { get; set; } = null!;
        public DbSet<PreferenciaAlertaUsuario> PreferenciasAlertaUsuario { get; set; } = null!;
        public DbSet<AlertaEnviada> AlertasEnviadas { get; set; } = null!;
        public DbSet<SuscripcionPush> SuscripcionesPush { get; set; } = null!;
        public DbSet<OrdenTrabajo> OrdenesTrabajo { get; set; } = null!;
        public DbSet<OrdenTrabajoDetalle> OrdenesTrabajoDetalle { get; set; } = null!;
        public DbSet<EnlaceOrdenTrabajo> EnlacesOrdenTrabajo { get; set; } = null!;
        public DbSet<DocumentoExtraido> DocumentosExtraidos { get; set; } = null!;
        public DbSet<ImportacionMapa> ImportacionesMapa { get; set; } = null!;
        public DbSet<MapaLoteResumen> MapasLoteResumen { get; set; } = null!;
        public DbSet<ClienteAsesor> ClientesAsesor { get; set; } = null!;
        public DbSet<MarcaClienteAsesor> MarcasClienteAsesor { get; set; } = null!;
        public DbSet<AdjuntoOrdenTrabajo> AdjuntosOrdenTrabajo { get; set; } = null!;
        public DbSet<AuditoriaExportacion> AuditoriasExportacion { get; set; } = null!;
        public DbSet<MensajeWebhookWhatsApp> MensajesWebhookWhatsApp { get; set; } = null!;

        partial void ConfigurarFase2(ModelBuilder modelBuilder)
        {
            // ===============================
            // Columnas nuevas en entidades existentes
            // ===============================
            modelBuilder.Entity<PlanLicencia>(entity =>
            {
                entity.Property(e => e.PermiteWhatsApp).HasDefaultValue(false);
            });

            modelBuilder.Entity<Producto>(entity =>
            {
                entity.Property(e => e.RegistroSENASA).HasMaxLength(50);
                entity.Property(e => e.PrincipioActivo).HasMaxLength(200);
            });

            modelBuilder.Entity<CompraProducto>(entity =>
            {
                entity.Property(e => e.NumeroRemito).HasMaxLength(100);
                entity.Property(e => e.FechaRemito).HasColumnType("date");
            });

            modelBuilder.Entity<MarcaAsesor>(entity =>
            {
                entity.Property(e => e.ColorPrimario).HasMaxLength(7);
                entity.Property(e => e.ColorSecundario).HasMaxLength(7);
                entity.Property(e => e.TextoPie).HasMaxLength(500);
            });

            // ===============================
            // Ola 1: captura conversacional
            // ===============================
            modelBuilder.Entity<VinculoWhatsApp>(entity =>
            {
                entity.ToTable("VinculosWhatsApp");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TelefonoNormalizado).IsRequired().HasMaxLength(32);
                entity.Property(e => e.Estado).HasConversion<int>().HasColumnType("int");
                entity.Property(e => e.CodigoVerificacionHash).HasMaxLength(128);
                entity.Property(e => e.Activo).HasDefaultValue(true);

                entity.HasIndex(e => e.IdLicencia).HasDatabaseName("IX_VinculosWhatsApp_IdLicencia");
                entity.HasIndex(e => e.IdUsuario).HasDatabaseName("IX_VinculosWhatsApp_IdUsuario");
                entity.HasIndex(e => new { e.IdLicencia, e.TelefonoNormalizado })
                    .IsUnique()
                    .HasFilter("[Activo] = 1")
                    .HasDatabaseName("UX_VinculosWhatsApp_IdLicencia_TelefonoNormalizado");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.Usuario)
                    .WithMany()
                    .HasForeignKey(e => e.IdUsuario)
                    .OnDelete(DeleteBehavior.NoAction);
            });

            modelBuilder.Entity<CapturaEntrante>(entity =>
            {
                entity.ToTable("CapturasEntrantes");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Canal).HasConversion<int>().HasColumnType("int");
                entity.Property(e => e.ProveedorMessageId).IsRequired().HasMaxLength(200);
                entity.Property(e => e.TipoMensaje).HasConversion<int>().HasColumnType("int");
                entity.Property(e => e.Texto).HasMaxLength(4000);
                entity.Property(e => e.Transcripcion).HasMaxLength(4000);
                entity.Property(e => e.Estado).HasConversion<int>().HasColumnType("int");
                entity.Property(e => e.Error).HasMaxLength(1000);

                entity.HasIndex(e => e.ProveedorMessageId)
                    .IsUnique()
                    .HasDatabaseName("UX_CapturasEntrantes_ProveedorMessageId");
                entity.HasIndex(e => e.IdLicencia).HasDatabaseName("IX_CapturasEntrantes_IdLicencia");
                entity.HasIndex(e => e.IdUsuario).HasDatabaseName("IX_CapturasEntrantes_IdUsuario");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.Usuario)
                    .WithMany()
                    .HasForeignKey(e => e.IdUsuario)
                    .OnDelete(DeleteBehavior.NoAction);
            });

            modelBuilder.Entity<ConsumoServicio>(entity =>
            {
                entity.ToTable("ConsumosServicio");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Servicio).IsRequired().HasMaxLength(50);
                entity.Property(e => e.Periodo).IsRequired().HasMaxLength(6);
                entity.Property(e => e.CostoEstimadoUsd).HasColumnType("decimal(18,6)");

                entity.HasIndex(e => e.IdLicencia).HasDatabaseName("IX_ConsumosServicio_IdLicencia");
                entity.HasIndex(e => new { e.IdLicencia, e.Servicio, e.Periodo })
                    .IsUnique()
                    .HasDatabaseName("UX_ConsumosServicio_IdLicencia_Servicio_Periodo");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // ===============================
            // Ola 3: alertas y push
            // ===============================
            modelBuilder.Entity<ReglaAlerta>(entity =>
            {
                entity.ToTable("ReglasAlerta");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Tipo).HasConversion<int>().HasColumnType("int");
                entity.Property(e => e.Canales).IsRequired().HasMaxLength(100);
                entity.Property(e => e.Descripcion).HasMaxLength(300);
                entity.Property(e => e.Activa).HasDefaultValue(true);

                entity.HasIndex(e => e.IdLicencia).HasDatabaseName("IX_ReglasAlerta_IdLicencia");
                entity.HasIndex(e => new { e.IdLicencia, e.Activa }).HasDatabaseName("IX_ReglasAlerta_IdLicencia_Activa");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<PreferenciaAlertaUsuario>(entity =>
            {
                entity.ToTable("PreferenciasAlertaUsuario");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Canal).IsRequired().HasMaxLength(30);
                entity.Property(e => e.Activo).HasDefaultValue(true);

                entity.HasIndex(e => e.IdLicencia).HasDatabaseName("IX_PreferenciasAlertaUsuario_IdLicencia");
                entity.HasIndex(e => new { e.IdLicencia, e.IdUsuario, e.Canal })
                    .IsUnique()
                    .HasDatabaseName("UX_PreferenciasAlertaUsuario_IdLicencia_IdUsuario_Canal");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<AlertaEnviada>(entity =>
            {
                entity.ToTable("AlertasEnviadas");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Tipo).HasConversion<int>().HasColumnType("int");
                entity.Property(e => e.ClaveDedupe).IsRequired().HasMaxLength(200);
                entity.Property(e => e.Canal).IsRequired().HasMaxLength(30);
                entity.Property(e => e.Estado).HasConversion<int>().HasColumnType("int");
                entity.Property(e => e.Mensaje).HasMaxLength(1000);
                entity.Property(e => e.Error).HasMaxLength(1000);

                entity.HasIndex(e => e.IdLicencia).HasDatabaseName("IX_AlertasEnviadas_IdLicencia");
                entity.HasIndex(e => new { e.IdLicencia, e.ClaveDedupe, e.Canal })
                    .IsUnique()
                    .HasDatabaseName("UX_AlertasEnviadas_IdLicencia_ClaveDedupe_Canal");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<SuscripcionPush>(entity =>
            {
                entity.ToTable("SuscripcionesPush");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Endpoint).IsRequired().HasMaxLength(2048);
                entity.Property(e => e.EndpointHash).IsRequired().HasMaxLength(64);
                entity.Property(e => e.P256dh).IsRequired().HasMaxLength(512);
                entity.Property(e => e.Auth).IsRequired().HasMaxLength(256);
                entity.Property(e => e.UserAgent).HasMaxLength(300);
                entity.Property(e => e.Activa).HasDefaultValue(true);

                entity.HasIndex(e => e.IdLicencia).HasDatabaseName("IX_SuscripcionesPush_IdLicencia");
                entity.HasIndex(e => e.IdUsuario).HasDatabaseName("IX_SuscripcionesPush_IdUsuario");
                entity.HasIndex(e => new { e.IdLicencia, e.EndpointHash })
                    .IsUnique()
                    .HasDatabaseName("UX_SuscripcionesPush_IdLicencia_EndpointHash");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // ===============================
            // Ola 4: órdenes de trabajo
            // ===============================
            modelBuilder.Entity<OrdenTrabajo>(entity =>
            {
                entity.ToTable("OrdenesTrabajo");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TipoLabor).HasConversion<int>().HasColumnType("int");
                entity.Property(e => e.FechaPlanificada).HasColumnType("date");
                entity.Property(e => e.Estado).HasConversion<int>().HasColumnType("int");
                entity.Property(e => e.Observaciones).HasMaxLength(2000);
                entity.Property(e => e.CondicionesTecnicas).HasMaxLength(1000);
                entity.Property(e => e.ObservacionesConfirmacion).HasMaxLength(1000);

                entity.HasIndex(e => e.IdLicencia).HasDatabaseName("IX_OrdenesTrabajo_IdLicencia");
                entity.HasIndex(e => new { e.IdLicencia, e.IdCampania }).HasDatabaseName("IX_OrdenesTrabajo_IdLicencia_IdCampania");
                entity.HasIndex(e => new { e.IdCampania, e.Estado }).HasDatabaseName("IX_OrdenesTrabajo_IdCampania_Estado");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.Campo)
                    .WithMany()
                    .HasForeignKey(e => e.IdCampo)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.Campania)
                    .WithMany()
                    .HasForeignKey(e => e.IdCampania)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.Lote)
                    .WithMany()
                    .HasForeignKey(e => e.IdLote)
                    .IsRequired(false)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasMany(e => e.Detalles)
                    .WithOne(d => d.OrdenTrabajo)
                    .HasForeignKey(d => d.IdOrdenTrabajo)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<OrdenTrabajoDetalle>(entity =>
            {
                entity.ToTable("OrdenesTrabajoDetalle");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.ProductoTexto).HasMaxLength(200);
                entity.Property(e => e.Dosis).HasColumnType("decimal(18,4)");
                entity.Property(e => e.Unidad).HasMaxLength(30);
                entity.Property(e => e.Observacion).HasMaxLength(500);

                entity.HasIndex(e => e.IdLicencia).HasDatabaseName("IX_OrdenesTrabajoDetalle_IdLicencia");
                entity.HasIndex(e => e.IdOrdenTrabajo).HasDatabaseName("IX_OrdenesTrabajoDetalle_IdOrdenTrabajo");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<EnlaceOrdenTrabajo>(entity =>
            {
                entity.ToTable("EnlacesOrdenTrabajo");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TokenHash).IsRequired().HasMaxLength(128);

                entity.HasIndex(e => e.TokenHash)
                    .IsUnique()
                    .HasDatabaseName("UX_EnlacesOrdenTrabajo_TokenHash");
                entity.HasIndex(e => e.IdLicencia).HasDatabaseName("IX_EnlacesOrdenTrabajo_IdLicencia");
                entity.HasIndex(e => e.IdOrdenTrabajo).HasDatabaseName("IX_EnlacesOrdenTrabajo_IdOrdenTrabajo");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.OrdenTrabajo)
                    .WithMany()
                    .HasForeignKey(e => e.IdOrdenTrabajo)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<AdjuntoOrdenTrabajo>(entity =>
            {
                entity.ToTable("AdjuntosOrdenTrabajo");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Tipo).IsRequired().HasMaxLength(20);
                entity.Property(e => e.NombreArchivo).IsRequired().HasMaxLength(255);
                entity.Property(e => e.ContentType).IsRequired().HasMaxLength(100);
                entity.Property(e => e.Contenido).HasColumnType("varbinary(max)");

                entity.HasIndex(e => e.IdLicencia).HasDatabaseName("IX_AdjuntosOrdenTrabajo_IdLicencia");
                entity.HasIndex(e => e.IdOrdenTrabajo).HasDatabaseName("IX_AdjuntosOrdenTrabajo_IdOrdenTrabajo");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.OrdenTrabajo)
                    .WithMany()
                    .HasForeignKey(e => e.IdOrdenTrabajo)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // ===============================
            // Ola 2: documentos extraídos
            // ===============================
            modelBuilder.Entity<DocumentoExtraido>(entity =>
            {
                entity.ToTable("DocumentosExtraidos");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.NombreArchivo).IsRequired().HasMaxLength(300);
                entity.Property(e => e.TipoContenido).IsRequired().HasMaxLength(100);
                entity.Property(e => e.TipoDocumento).IsRequired().HasMaxLength(50);
                entity.Property(e => e.Estado).HasConversion<int>().HasColumnType("int");
                entity.Property(e => e.Error).HasMaxLength(1000);

                entity.HasIndex(e => e.IdLicencia).HasDatabaseName("IX_DocumentosExtraidos_IdLicencia");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // ===============================
            // Ola 5: importación de mapas
            // ===============================
            modelBuilder.Entity<ImportacionMapa>(entity =>
            {
                entity.ToTable("ImportacionesMapa");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.NombreArchivo).IsRequired().HasMaxLength(300);
                entity.Property(e => e.Formato).IsRequired().HasMaxLength(20);
                entity.Property(e => e.Estado).IsRequired().HasMaxLength(30);
                entity.Property(e => e.MensajeError).HasMaxLength(1000);

                entity.HasIndex(e => e.IdLicencia).HasDatabaseName("IX_ImportacionesMapa_IdLicencia");
                entity.HasIndex(e => new { e.IdLicencia, e.IdCampania }).HasDatabaseName("IX_ImportacionesMapa_IdLicencia_IdCampania");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasMany(e => e.Resumenes)
                    .WithOne(r => r.ImportacionMapa)
                    .HasForeignKey(r => r.IdImportacionMapa)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<MapaLoteResumen>(entity =>
            {
                entity.ToTable("MapasLoteResumen");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.RendimientoPorHa).HasColumnType("decimal(18,4)");
                entity.Property(e => e.Superficie).HasColumnType("decimal(18,4)");
                entity.Property(e => e.Cultivo).HasMaxLength(100);
                entity.Property(e => e.Fecha).HasColumnType("date");
                entity.Property(e => e.Observacion).HasMaxLength(500);

                entity.HasIndex(e => e.IdLicencia).HasDatabaseName("IX_MapasLoteResumen_IdLicencia");
                entity.HasIndex(e => e.IdImportacionMapa).HasDatabaseName("IX_MapasLoteResumen_IdImportacionMapa");
                entity.HasIndex(e => e.IdLote).HasDatabaseName("IX_MapasLoteResumen_IdLote");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // ===============================
            // Ola 6: cartera de asesores
            // ===============================
            modelBuilder.Entity<ClienteAsesor>(entity =>
            {
                entity.ToTable("ClientesAsesor");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Nombre).IsRequired().HasMaxLength(200);
                entity.Property(e => e.CUIT).HasMaxLength(20);
                entity.Property(e => e.Contacto).HasMaxLength(200);
                entity.Property(e => e.Email).HasMaxLength(200);
                entity.Property(e => e.Telefono).HasMaxLength(50);
                entity.Property(e => e.Observacion).HasMaxLength(1000);
                entity.Property(e => e.Activo).HasDefaultValue(true);

                entity.HasIndex(e => e.IdLicencia).HasDatabaseName("IX_ClientesAsesor_IdLicencia");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<MarcaClienteAsesor>(entity =>
            {
                entity.ToTable("MarcasClienteAsesor");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.NombreComercial).IsRequired().HasMaxLength(150);
                entity.Property(e => e.EmailContacto).HasMaxLength(256);
                entity.Property(e => e.TelefonoContacto).HasMaxLength(50);
                entity.Property(e => e.ColorPrimario).HasMaxLength(7);
                entity.Property(e => e.ColorSecundario).HasMaxLength(7);
                entity.Property(e => e.TextoPie).HasMaxLength(500);
                entity.Property(e => e.LogoContentType).HasMaxLength(50);
                entity.Property(e => e.LogoVersion).HasMaxLength(64);
                entity.Property(e => e.LogoContenido).HasColumnType("varbinary(max)");

                entity.HasIndex(e => new { e.IdLicencia, e.IdClienteAsesor })
                    .IsUnique()
                    .HasDatabaseName("UX_MarcasClienteAsesor_IdLicencia_IdClienteAsesor");
                entity.HasIndex(e => e.IdClienteAsesor)
                    .HasDatabaseName("IX_MarcasClienteAsesor_IdClienteAsesor");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.ClienteAsesor)
                    .WithMany()
                    .HasForeignKey(e => e.IdClienteAsesor)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // ===============================
            // Ola 5: auditoría de exportaciones contables
            // ===============================
            modelBuilder.Entity<AuditoriaExportacion>(entity =>
            {
                entity.ToTable("AuditoriasExportacion");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Formato).IsRequired().HasMaxLength(10);
                entity.Property(e => e.NombreArchivo).IsRequired().HasMaxLength(300);
                entity.Property(e => e.FiltrosJson).HasMaxLength(1000);

                entity.HasIndex(e => e.IdLicencia).HasDatabaseName("IX_AuditoriasExportacion_IdLicencia");
                entity.HasIndex(e => e.IdCampania).HasDatabaseName("IX_AuditoriasExportacion_IdCampania");
                entity.HasIndex(e => e.RegistrationDate).HasDatabaseName("IX_AuditoriasExportacion_RegistrationDate");

                entity.HasOne<Licencia>()
                    .WithMany()
                    .HasForeignKey(e => e.IdLicencia)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // ===============================
            // Ola 1: cola persistente del webhook WhatsApp
            // ===============================
            modelBuilder.Entity<MensajeWebhookWhatsApp>(entity =>
            {
                entity.ToTable("MensajesWebhookWhatsApp");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.ProveedorMessageId).IsRequired().HasMaxLength(200);
                entity.Property(e => e.Telefono).IsRequired().HasMaxLength(50);
                entity.Property(e => e.Texto).HasMaxLength(4000);
                entity.Property(e => e.MediaId).HasMaxLength(300);
                entity.Property(e => e.MimeType).HasMaxLength(100);
                entity.Property(e => e.Estado).HasConversion<int>().HasColumnType("int");
                entity.Property(e => e.Error).HasMaxLength(1000);
                entity.Property(e => e.ProximoIntento).HasColumnType("datetime2");
                entity.Property(e => e.FechaInicioProcesamiento).HasColumnType("datetime2");
                entity.Property(e => e.FechaFinProcesamiento).HasColumnType("datetime2");

                entity.HasIndex(e => e.ProveedorMessageId)
                    .IsUnique()
                    .HasDatabaseName("UX_MensajesWebhookWhatsApp_ProveedorMessageId");
                entity.HasIndex(e => new { e.Estado, e.ProximoIntento })
                    .HasDatabaseName("IX_MensajesWebhookWhatsApp_Estado_ProximoIntento");
            });
        }
    }
}
