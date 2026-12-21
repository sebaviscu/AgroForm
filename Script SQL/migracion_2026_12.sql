/*
=====================================================================
Migración incremental para bases existentes (diciembre 2026).
No elimina la base. Ejecutar sobre una copia/backup y luego
fks_compuestas.sql + rls_multitenancy.sql.
=====================================================================
*/
USE AgroForm;
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

/* 1. Estados fenológicos opcionales */
IF COL_LENGTH('dbo.EstadosFenologicos', 'IdLicencia') IS NULL
    ALTER TABLE dbo.EstadosFenologicos ADD IdLicencia INT NULL;
GO

UPDATE ef
SET ef.IdLicencia = c.IdLicencia
FROM dbo.EstadosFenologicos ef
INNER JOIN dbo.Cultivos c ON c.Id = ef.IdCultivo
WHERE ef.IdLicencia IS NULL AND c.IdLicencia IS NOT NULL;
GO

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_EstadosFenologicos_Licencias')
    ALTER TABLE dbo.EstadosFenologicos
        ADD CONSTRAINT FK_EstadosFenologicos_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE NO ACTION;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_EstadosFenologicos_IdLicencia')
    CREATE INDEX IX_EstadosFenologicos_IdLicencia ON dbo.EstadosFenologicos(IdLicencia);
GO

/* 2. LotesGeometria multi-tenant */
IF COL_LENGTH('dbo.LotesGeometria', 'IdLicencia') IS NULL
    ALTER TABLE dbo.LotesGeometria ADD IdLicencia INT NULL;
GO

UPDATE g
SET g.IdLicencia = l.IdLicencia
FROM dbo.LotesGeometria g
INNER JOIN dbo.Lotes l ON l.Id = g.IdLote
WHERE g.IdLicencia IS NULL;
GO

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_LotesGeometria_Licencias')
    ALTER TABLE dbo.LotesGeometria
        ADD CONSTRAINT FK_LotesGeometria_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_LotesGeometria_IdLicencia')
    CREATE INDEX IX_LotesGeometria_IdLicencia ON dbo.LotesGeometria(IdLicencia);
GO

/* 3. Email único global (abortar si hay duplicados) */
IF EXISTS (
    SELECT 1
    FROM dbo.Usuarios
    GROUP BY Email
    HAVING COUNT(*) > 1)
BEGIN
    THROW 51010, N'Hay emails duplicados en Usuarios. Resolverlos antes de crear el índice único.', 1;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Usuarios_Email')
    CREATE UNIQUE INDEX IX_Usuarios_Email ON dbo.Usuarios(Email);
GO

/* 6. Reporte de cierre: snapshot de acopio */
IF COL_LENGTH('dbo.ReporteCierreCampania', 'ResumenAcopioJson') IS NULL
    ALTER TABLE dbo.ReporteCierreCampania ADD ResumenAcopioJson NVARCHAR(MAX) NULL;
GO

PRINT 'Migración incremental aplicada. Continuar con fks_compuestas.sql y rls_multitenancy.sql.';
