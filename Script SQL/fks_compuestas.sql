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
           END
    FROM sys.tables t
    INNER JOIN sys.columns c
        ON c.object_id = t.object_id
    WHERE SCHEMA_NAME(t.schema_id) = N'dbo'
      AND c.name IN (N'IdCampo', N'IdCampania', N'IdLote')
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

PRINT 'FKs compuestas (Id, IdLicencia) aplicadas.';
