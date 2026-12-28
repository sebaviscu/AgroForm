/*
=====================================================================
FKs compuestas (Id, IdLicencia) para cerrar referencias cruzadas.
Ejecutar después de base_datos.sql y antes de cargar datos.
Es idempotente.
=====================================================================
*/
USE AgroForm;
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

/* Claves alternas en los padres: (Id, IdLicencia) */
IF NOT EXISTS (SELECT 1 FROM sys.key_constraints WHERE name = N'UQ_Campos_Id_IdLicencia')
    ALTER TABLE dbo.Campos ADD CONSTRAINT UQ_Campos_Id_IdLicencia UNIQUE (Id, IdLicencia);
IF NOT EXISTS (SELECT 1 FROM sys.key_constraints WHERE name = N'UQ_Campanias_Id_IdLicencia')
    ALTER TABLE dbo.Campanias ADD CONSTRAINT UQ_Campanias_Id_IdLicencia UNIQUE (Id, IdLicencia);
IF NOT EXISTS (SELECT 1 FROM sys.key_constraints WHERE name = N'UQ_Lotes_Id_IdLicencia')
    ALTER TABLE dbo.Lotes ADD CONSTRAINT UQ_Lotes_Id_IdLicencia UNIQUE (Id, IdLicencia);
IF OBJECT_ID(N'dbo.Productos', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.key_constraints WHERE name = N'UQ_Productos_Id_IdLicencia')
    ALTER TABLE dbo.Productos ADD CONSTRAINT UQ_Productos_Id_IdLicencia UNIQUE (Id, IdLicencia);
IF OBJECT_ID(N'dbo.Depositos', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.key_constraints WHERE name = N'UQ_Depositos_Id_IdLicencia')
    ALTER TABLE dbo.Depositos ADD CONSTRAINT UQ_Depositos_Id_IdLicencia UNIQUE (Id, IdLicencia);
IF OBJECT_ID(N'dbo.ComprasProducto', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.key_constraints WHERE name = N'UQ_ComprasProducto_Id_IdLicencia')
    ALTER TABLE dbo.ComprasProducto ADD CONSTRAINT UQ_ComprasProducto_Id_IdLicencia UNIQUE (Id, IdLicencia);
IF OBJECT_ID(N'dbo.CompraProductoDetalle', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.key_constraints WHERE name = N'UQ_CompraProductoDetalle_Id_IdLicencia')
    ALTER TABLE dbo.CompraProductoDetalle ADD CONSTRAINT UQ_CompraProductoDetalle_Id_IdLicencia UNIQUE (Id, IdLicencia);
/* Fase 2: padres de tablas hijas de tenant */
IF OBJECT_ID(N'dbo.OrdenesTrabajo', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.key_constraints WHERE name = N'UQ_OrdenesTrabajo_Id_IdLicencia')
    ALTER TABLE dbo.OrdenesTrabajo ADD CONSTRAINT UQ_OrdenesTrabajo_Id_IdLicencia UNIQUE (Id, IdLicencia);
IF OBJECT_ID(N'dbo.ImportacionesMapa', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.key_constraints WHERE name = N'UQ_ImportacionesMapa_Id_IdLicencia')
    ALTER TABLE dbo.ImportacionesMapa ADD CONSTRAINT UQ_ImportacionesMapa_Id_IdLicencia UNIQUE (Id, IdLicencia);
IF OBJECT_ID(N'dbo.ClientesAsesor', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.key_constraints WHERE name = N'UQ_ClientesAsesor_Id_IdLicencia')
    ALTER TABLE dbo.ClientesAsesor ADD CONSTRAINT UQ_ClientesAsesor_Id_IdLicencia UNIQUE (Id, IdLicencia);
GO

DECLARE @tabla SYSNAME;
DECLARE @columna SYSNAME;
DECLARE @padre SYSNAME;
DECLARE @constraint SYSNAME;
DECLARE @sql NVARCHAR(MAX);

DECLARE cursorFk CURSOR LOCAL FAST_FORWARD FOR
    SELECT t.name, c.name,
           CASE c.name
               WHEN N'IdCampo' THEN N'Campos'
               WHEN N'IdCampania' THEN N'Campanias'
               WHEN N'IdLote' THEN N'Lotes'
               WHEN N'IdProducto' THEN N'Productos'
               WHEN N'IdDeposito' THEN N'Depositos'
               WHEN N'IdProductoStock' THEN N'Productos'
               WHEN N'IdDepositoStock' THEN N'Depositos'
           END
    FROM sys.tables t
    INNER JOIN sys.columns c
        ON c.object_id = t.object_id
    WHERE SCHEMA_NAME(t.schema_id) = N'dbo'
      AND c.name IN (N'IdCampo', N'IdCampania', N'IdLote', N'IdProducto', N'IdDeposito', N'IdProductoStock', N'IdDepositoStock')
      -- La auditoría de exportaciones es denormalizada: conserva los IDs
      -- históricos aunque se borre la campaña/campo/lote; sólo FK a Licencias.
      AND t.name <> N'AuditoriasExportacion'
      AND EXISTS (
          SELECT 1 FROM sys.columns lic
          WHERE lic.object_id = t.object_id AND lic.name = N'IdLicencia');

OPEN cursorFk;
FETCH NEXT FROM cursorFk INTO @tabla, @columna, @padre;

WHILE @@FETCH_STATUS = 0
BEGIN
    SET @constraint = N'FK_' + @tabla + N'_' + @padre + N'_Tenant';

    IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = @constraint)
    BEGIN
        SET @sql = N'
ALTER TABLE dbo.' + QUOTENAME(@tabla) + N'
    WITH CHECK ADD CONSTRAINT ' + QUOTENAME(@constraint) + N'
    FOREIGN KEY (' + QUOTENAME(@columna) + N', IdLicencia)
    REFERENCES dbo.' + QUOTENAME(@padre) + N'(Id, IdLicencia);';

        EXEC sys.sp_executesql @sql;
    END

    FETCH NEXT FROM cursorFk INTO @tabla, @columna, @padre;
END

CLOSE cursorFk;
DEALLOCATE cursorFk;
GO

/* Limpieza idempotente: versiones previas del cursor crearon FKs NO ACTION
   desde AuditoriasExportacion a Campanias/Campos/Lotes, que bloqueaban bajas. */
IF OBJECT_ID(N'dbo.AuditoriasExportacion', N'U') IS NOT NULL
BEGIN
    IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_AuditoriasExportacion_Campanias_Tenant')
        ALTER TABLE dbo.AuditoriasExportacion DROP CONSTRAINT FK_AuditoriasExportacion_Campanias_Tenant;
    IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_AuditoriasExportacion_Campos_Tenant')
        ALTER TABLE dbo.AuditoriasExportacion DROP CONSTRAINT FK_AuditoriasExportacion_Campos_Tenant;
    IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_AuditoriasExportacion_Lotes_Tenant')
        ALTER TABLE dbo.AuditoriasExportacion DROP CONSTRAINT FK_AuditoriasExportacion_Lotes_Tenant;
END
GO

/* FKs de compras/movimientos de stock (simples para bases previas y compuestas por licencia) */
IF OBJECT_ID(N'dbo.MovimientosStock', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.ComprasProducto', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_MovimientosStock_ComprasProducto')
    ALTER TABLE dbo.MovimientosStock WITH CHECK ADD CONSTRAINT FK_MovimientosStock_ComprasProducto
        FOREIGN KEY (IdCompraProducto) REFERENCES dbo.ComprasProducto(Id) ON DELETE NO ACTION;
IF OBJECT_ID(N'dbo.MovimientosStock', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.CompraProductoDetalle', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_MovimientosStock_CompraProductoDetalle')
    ALTER TABLE dbo.MovimientosStock WITH CHECK ADD CONSTRAINT FK_MovimientosStock_CompraProductoDetalle
        FOREIGN KEY (IdCompraProductoDetalle) REFERENCES dbo.CompraProductoDetalle(Id) ON DELETE NO ACTION;
GO

IF OBJECT_ID(N'dbo.CompraProductoDetalle', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_CompraProductoDetalle_ComprasProducto_Tenant')
    ALTER TABLE dbo.CompraProductoDetalle WITH CHECK ADD CONSTRAINT FK_CompraProductoDetalle_ComprasProducto_Tenant
        FOREIGN KEY (IdCompraProducto, IdLicencia) REFERENCES dbo.ComprasProducto(Id, IdLicencia);
IF OBJECT_ID(N'dbo.MovimientosStock', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.ComprasProducto', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_MovimientosStock_ComprasProducto_Tenant')
    ALTER TABLE dbo.MovimientosStock WITH CHECK ADD CONSTRAINT FK_MovimientosStock_ComprasProducto_Tenant
        FOREIGN KEY (IdCompraProducto, IdLicencia) REFERENCES dbo.ComprasProducto(Id, IdLicencia);
IF OBJECT_ID(N'dbo.MovimientosStock', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.CompraProductoDetalle', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_MovimientosStock_CompraProductoDetalle_Tenant')
    ALTER TABLE dbo.MovimientosStock WITH CHECK ADD CONSTRAINT FK_MovimientosStock_CompraProductoDetalle_Tenant
        FOREIGN KEY (IdCompraProductoDetalle, IdLicencia) REFERENCES dbo.CompraProductoDetalle(Id, IdLicencia);
GO

/* Fase 2: hijas de tenant (detalles, enlaces, resúmenes y cliente del campo) */
IF OBJECT_ID(N'dbo.OrdenesTrabajoDetalle', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.OrdenesTrabajo', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_OrdenesTrabajoDetalle_OrdenesTrabajo_Tenant')
    ALTER TABLE dbo.OrdenesTrabajoDetalle WITH CHECK ADD CONSTRAINT FK_OrdenesTrabajoDetalle_OrdenesTrabajo_Tenant
        FOREIGN KEY (IdOrdenTrabajo, IdLicencia) REFERENCES dbo.OrdenesTrabajo(Id, IdLicencia);
IF OBJECT_ID(N'dbo.EnlacesOrdenTrabajo', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.OrdenesTrabajo', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_EnlacesOrdenTrabajo_OrdenesTrabajo_Tenant')
    ALTER TABLE dbo.EnlacesOrdenTrabajo WITH CHECK ADD CONSTRAINT FK_EnlacesOrdenTrabajo_OrdenesTrabajo_Tenant
        FOREIGN KEY (IdOrdenTrabajo, IdLicencia) REFERENCES dbo.OrdenesTrabajo(Id, IdLicencia);
IF OBJECT_ID(N'dbo.MapasLoteResumen', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.ImportacionesMapa', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_MapasLoteResumen_ImportacionesMapa_Tenant')
    ALTER TABLE dbo.MapasLoteResumen WITH CHECK ADD CONSTRAINT FK_MapasLoteResumen_ImportacionesMapa_Tenant
        FOREIGN KEY (IdImportacionMapa, IdLicencia) REFERENCES dbo.ImportacionesMapa(Id, IdLicencia);
IF OBJECT_ID(N'dbo.Campos', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.ClientesAsesor', N'U') IS NOT NULL
   AND COL_LENGTH('dbo.Campos', 'IdClienteAsesor') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_Campos_ClientesAsesor_Tenant')
    ALTER TABLE dbo.Campos WITH CHECK ADD CONSTRAINT FK_Campos_ClientesAsesor_Tenant
        FOREIGN KEY (IdClienteAsesor, IdLicencia) REFERENCES dbo.ClientesAsesor(Id, IdLicencia);
IF OBJECT_ID(N'dbo.Usuarios', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.ClientesAsesor', N'U') IS NOT NULL
   AND COL_LENGTH('dbo.Usuarios', 'IdClienteAsesor') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_Usuarios_ClientesAsesor_Tenant')
    ALTER TABLE dbo.Usuarios WITH CHECK ADD CONSTRAINT FK_Usuarios_ClientesAsesor_Tenant
        FOREIGN KEY (IdClienteAsesor, IdLicencia) REFERENCES dbo.ClientesAsesor(Id, IdLicencia);
IF OBJECT_ID(N'dbo.AdjuntosOrdenTrabajo', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.OrdenesTrabajo', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_AdjuntosOrdenTrabajo_OrdenesTrabajo_Tenant')
    ALTER TABLE dbo.AdjuntosOrdenTrabajo WITH CHECK ADD CONSTRAINT FK_AdjuntosOrdenTrabajo_OrdenesTrabajo_Tenant
        FOREIGN KEY (IdOrdenTrabajo, IdLicencia) REFERENCES dbo.OrdenesTrabajo(Id, IdLicencia);
IF OBJECT_ID(N'dbo.MarcasClienteAsesor', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.ClientesAsesor', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_MarcasClienteAsesor_ClientesAsesor_Tenant')
    ALTER TABLE dbo.MarcasClienteAsesor WITH CHECK ADD CONSTRAINT FK_MarcasClienteAsesor_ClientesAsesor_Tenant
        FOREIGN KEY (IdClienteAsesor, IdLicencia) REFERENCES dbo.ClientesAsesor(Id, IdLicencia);
GO

PRINT 'FKs compuestas (Id, IdLicencia) aplicadas.';
