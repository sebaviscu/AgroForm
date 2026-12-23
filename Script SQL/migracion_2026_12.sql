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

/* 4. Registro público: tokens de activación y auditoría de mails.
   El backfill de EmailConfirmed corre solo en la primera aplicación (cuando
   la tabla todavía no existe): los usuarios previos ya existían y no pasan
   por el flujo de activación. No ejecutar el UPDATE en re-ejecuciones para no
   confirmar cuentas pendientes creadas después por el registro público. */
IF OBJECT_ID('dbo.TokensUsuario', 'U') IS NULL
BEGIN
    SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;

        CREATE TABLE dbo.TokensUsuario (
            Id INT IDENTITY(1,1) PRIMARY KEY,
            IdLicencia INT NOT NULL,
            IdUsuario INT NOT NULL,
            Tipo NVARCHAR(50) NOT NULL,
            TokenHash NVARCHAR(64) NOT NULL,
            FechaCreacion DATETIME2 NOT NULL,
            FechaExpiracion DATETIME2 NOT NULL,
            FechaUso DATETIME2 NULL,
            RegistrationDate DATETIME NULL,
            RegistrationUser NVARCHAR(150) NULL,
            ModificationDate DATETIME NULL,
            ModificationUser NVARCHAR(150) NULL,
            CONSTRAINT FK_TokensUsuario_Licencias FOREIGN KEY (IdLicencia)
                REFERENCES dbo.Licencias(Id) ON DELETE NO ACTION,
            CONSTRAINT FK_TokensUsuario_Usuarios FOREIGN KEY (IdUsuario)
                REFERENCES dbo.Usuarios(Id) ON DELETE CASCADE
        );

        CREATE UNIQUE INDEX IX_TokensUsuario_TokenHash ON dbo.TokensUsuario(TokenHash);
        CREATE INDEX IX_TokensUsuario_IdUsuario ON dbo.TokensUsuario(IdUsuario);
        CREATE INDEX IX_TokensUsuario_IdLicencia ON dbo.TokensUsuario(IdLicencia);

        UPDATE dbo.Usuarios
        SET EmailConfirmed = 1
        WHERE EmailConfirmed = 0 OR EmailConfirmed IS NULL;

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO

IF OBJECT_ID('dbo.EmailEnviado', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.EmailEnviado (
        Id BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        Fecha DATETIME2 NOT NULL,
        Tipo NVARCHAR(50) NOT NULL,
        Destinatarios NVARCHAR(500) NOT NULL,
        Asunto NVARCHAR(300) NOT NULL,
        CuerpoHtml NVARCHAR(MAX) NOT NULL,
        Estado NVARCHAR(20) NOT NULL,
        Error NVARCHAR(MAX) NULL,
        Emisor NVARCHAR(150) NULL,
        Referencia NVARCHAR(100) NULL
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_EmailEnviado_Fecha' AND object_id = OBJECT_ID(N'dbo.EmailEnviado'))
    CREATE INDEX IX_EmailEnviado_Fecha ON dbo.EmailEnviado(Fecha);
GO

/* 5. Lluvia automática: RegistrosClima (IdCampania NULL, Origen, Fuente,
   ClaveExterna, Confirmado) y tabla Notificaciones (avisos agrupados). */
IF EXISTS (
    SELECT 1
    FROM sys.columns
    WHERE object_id = OBJECT_ID(N'dbo.RegistrosClima')
      AND name = N'IdCampania'
      AND is_nullable = 0)
    ALTER TABLE dbo.RegistrosClima ALTER COLUMN IdCampania INT NULL;
GO

IF COL_LENGTH('dbo.RegistrosClima', 'Origen') IS NULL
    ALTER TABLE dbo.RegistrosClima
        ADD Origen TINYINT NOT NULL CONSTRAINT DF_RegistrosClima_Origen DEFAULT 0;
GO

IF COL_LENGTH('dbo.RegistrosClima', 'Fuente') IS NULL
    ALTER TABLE dbo.RegistrosClima ADD Fuente NVARCHAR(50) NULL;
GO

IF COL_LENGTH('dbo.RegistrosClima', 'ClaveExterna') IS NULL
    ALTER TABLE dbo.RegistrosClima ADD ClaveExterna NVARCHAR(100) NULL;
GO

IF COL_LENGTH('dbo.RegistrosClima', 'Confirmado') IS NULL
    ALTER TABLE dbo.RegistrosClima
        ADD Confirmado BIT NOT NULL CONSTRAINT DF_RegistrosClima_Confirmado DEFAULT 0;
GO

IF OBJECT_ID(N'dbo.Notificaciones', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Notificaciones (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        IdUsuario INT NOT NULL,
        Tipo INT NOT NULL,
        FechaReferencia DATETIME NOT NULL,
        Mensaje NVARCHAR(500) NULL,
        Leida BIT NOT NULL CONSTRAINT DF_Notificaciones_Leida DEFAULT 0,
        FechaLeida DATETIME NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_Notificaciones_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE,
        CONSTRAINT FK_Notificaciones_Usuarios FOREIGN KEY (IdUsuario)
            REFERENCES dbo.Usuarios(Id) ON DELETE NO ACTION
    );
END
GO

/* 6. Reporte de cierre: snapshot de acopio */
IF COL_LENGTH('dbo.ReporteCierreCampania', 'ResumenAcopioJson') IS NULL
    ALTER TABLE dbo.ReporteCierreCampania ADD ResumenAcopioJson NVARCHAR(MAX) NULL;
GO

/* 7. NombreContacto de Licencias alineado con Usuario.Nombre (150 caracteres).
   El registro público valida hasta 150 y la columna original era NVARCHAR(100). */
IF COL_LENGTH('dbo.Licencias', 'NombreContacto') IS NOT NULL
   AND COL_LENGTH('dbo.Licencias', 'NombreContacto') < 300
BEGIN
    ALTER TABLE dbo.Licencias ALTER COLUMN NombreContacto NVARCHAR(150) NULL;
END
GO

/* 8. Precio de grano configurable por campania y cultivo.
   Tabla nueva: no requiere backfill y tolera reaplicaciones. */
IF OBJECT_ID(N'dbo.PreciosGrano', N'U') IS NULL
   AND OBJECT_ID(N'dbo.Campanias', N'U') IS NOT NULL
   AND OBJECT_ID(N'dbo.Cultivos', N'U') IS NOT NULL
   AND OBJECT_ID(N'dbo.Monedas', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.PreciosGrano (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        IdCampania INT NOT NULL,
        IdCultivo INT NOT NULL,
        IdMoneda INT NOT NULL,
        PrecioTonelada DECIMAL(18,2) NOT NULL,
        PrecioToneladaARS DECIMAL(18,2) NOT NULL,
        PrecioToneladaUSD DECIMAL(18,2) NOT NULL,
        FechaVigencia DATE NOT NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,

        CONSTRAINT FK_PreciosGrano_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE,
        CONSTRAINT FK_PreciosGrano_Campanias FOREIGN KEY (IdCampania)
            REFERENCES dbo.Campanias(Id) ON DELETE NO ACTION,
        CONSTRAINT FK_PreciosGrano_Cultivos FOREIGN KEY (IdCultivo)
            REFERENCES dbo.Cultivos(Id) ON DELETE NO ACTION,
        CONSTRAINT FK_PreciosGrano_Monedas FOREIGN KEY (IdMoneda)
            REFERENCES dbo.Monedas(Id) ON DELETE NO ACTION
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_PreciosGrano_IdLicencia_IdCampania_IdCultivo' AND object_id = OBJECT_ID(N'dbo.PreciosGrano'))
   AND OBJECT_ID(N'dbo.PreciosGrano', N'U') IS NOT NULL
    CREATE UNIQUE INDEX UX_PreciosGrano_IdLicencia_IdCampania_IdCultivo ON dbo.PreciosGrano(IdLicencia, IdCampania, IdCultivo);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_PreciosGrano_IdLicencia' AND object_id = OBJECT_ID(N'dbo.PreciosGrano'))
   AND OBJECT_ID(N'dbo.PreciosGrano', N'U') IS NOT NULL
    CREATE INDEX IX_PreciosGrano_IdLicencia ON dbo.PreciosGrano(IdLicencia);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_PreciosGrano_IdLicencia_IdCampania' AND object_id = OBJECT_ID(N'dbo.PreciosGrano'))
   AND OBJECT_ID(N'dbo.PreciosGrano', N'U') IS NOT NULL
    CREATE INDEX IX_PreciosGrano_IdLicencia_IdCampania ON dbo.PreciosGrano(IdLicencia, IdCampania);
GO

/* API keys por licencia (T1.2). Tabla nueva: no requiere backfill y tolera
   reaplicaciones. */
IF OBJECT_ID(N'dbo.ApiKeysLicencia', N'U') IS NULL
   AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.ApiKeysLicencia (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        Nombre NVARCHAR(150) NOT NULL,
        Prefijo NVARCHAR(16) NOT NULL,
        Hash NVARCHAR(64) NOT NULL,
        Activo BIT NOT NULL CONSTRAINT DF_ApiKeysLicencia_Activo DEFAULT 1,
        FechaExpiracion DATETIME2 NULL,
        FechaRevocacion DATETIME2 NULL,
        MotivoRevocacion NVARCHAR(300) NULL,
        UltimoUso DATETIME2 NULL,
        CantidadUsos BIGINT NOT NULL CONSTRAINT DF_ApiKeysLicencia_CantidadUsos DEFAULT 0,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,

        CONSTRAINT FK_ApiKeysLicencia_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_ApiKeysLicencia_Prefijo' AND object_id = OBJECT_ID(N'dbo.ApiKeysLicencia'))
   AND OBJECT_ID(N'dbo.ApiKeysLicencia', N'U') IS NOT NULL
    CREATE UNIQUE INDEX UX_ApiKeysLicencia_Prefijo ON dbo.ApiKeysLicencia(Prefijo);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ApiKeysLicencia_IdLicencia' AND object_id = OBJECT_ID(N'dbo.ApiKeysLicencia'))
   AND OBJECT_ID(N'dbo.ApiKeysLicencia', N'U') IS NOT NULL
    CREATE INDEX IX_ApiKeysLicencia_IdLicencia ON dbo.ApiKeysLicencia(IdLicencia);
GO

/* 9. Marca del asesor por licencia y enlaces públicos del cierre de campaña.
   Tablas nuevas: no requieren backfill y toleran reaplicaciones. */
IF OBJECT_ID(N'dbo.MarcasAsesor', N'U') IS NULL
   AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.MarcasAsesor (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        NombreComercial NVARCHAR(150) NOT NULL,
        EmailContacto NVARCHAR(256) NULL,
        TelefonoContacto NVARCHAR(50) NULL,
        LogoContenido VARBINARY(MAX) NULL,
        LogoContentType NVARCHAR(50) NULL,
        LogoVersion NVARCHAR(64) NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,

        CONSTRAINT FK_MarcasAsesor_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_MarcasAsesor_IdLicencia' AND object_id = OBJECT_ID(N'dbo.MarcasAsesor'))
   AND OBJECT_ID(N'dbo.MarcasAsesor', N'U') IS NOT NULL
    CREATE UNIQUE INDEX UX_MarcasAsesor_IdLicencia ON dbo.MarcasAsesor(IdLicencia);
GO

IF OBJECT_ID(N'dbo.ReportesCompartidos', N'U') IS NULL
   AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL
   AND OBJECT_ID(N'dbo.Campanias', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.ReportesCompartidos (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        IdCampania INT NOT NULL,
        TokenHash NVARCHAR(64) NOT NULL,
        FechaCreacion DATETIME2 NOT NULL,
        FechaExpiracion DATETIME2 NOT NULL,
        DiasVigencia INT NOT NULL,
        Revocado BIT NOT NULL CONSTRAINT DF_ReportesCompartidos_Revocado DEFAULT 0,
        FechaRevocacion DATETIME2 NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,

        CONSTRAINT FK_ReportesCompartidos_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE,
        CONSTRAINT FK_ReportesCompartidos_Campanias FOREIGN KEY (IdCampania)
            REFERENCES dbo.Campanias(Id) ON DELETE NO ACTION
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_ReportesCompartidos_TokenHash' AND object_id = OBJECT_ID(N'dbo.ReportesCompartidos'))
   AND OBJECT_ID(N'dbo.ReportesCompartidos', N'U') IS NOT NULL
    CREATE UNIQUE INDEX UX_ReportesCompartidos_TokenHash ON dbo.ReportesCompartidos(TokenHash);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ReportesCompartidos_IdLicencia' AND object_id = OBJECT_ID(N'dbo.ReportesCompartidos'))
   AND OBJECT_ID(N'dbo.ReportesCompartidos', N'U') IS NOT NULL
    CREATE INDEX IX_ReportesCompartidos_IdLicencia ON dbo.ReportesCompartidos(IdLicencia);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ReportesCompartidos_IdLicencia_IdCampania' AND object_id = OBJECT_ID(N'dbo.ReportesCompartidos'))
   AND OBJECT_ID(N'dbo.ReportesCompartidos', N'U') IS NOT NULL
    CREATE INDEX IX_ReportesCompartidos_IdLicencia_IdCampania ON dbo.ReportesCompartidos(IdLicencia, IdCampania);
GO

/* 10. Idempotencia de operaciones offline (sincronización de la PWA).
   Tabla nueva: no requiere backfill y tolera reaplicaciones. */
IF OBJECT_ID(N'dbo.OperacionesIdempotentes', N'U') IS NULL
   AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.OperacionesIdempotentes (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        ClaveIdempotencia NVARCHAR(64) NOT NULL,
        Tipo NVARCHAR(20) NOT NULL,
        IdResultado INT NULL,
        Fecha DATETIME NOT NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,

        CONSTRAINT FK_OperacionesIdempotentes_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE
    );
END
GO

IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_OperacionesIdempotentes_IdLicencia_ClaveIdempotencia' AND object_id = OBJECT_ID(N'dbo.OperacionesIdempotentes'))
    DROP INDEX UX_OperacionesIdempotentes_IdLicencia_ClaveIdempotencia ON dbo.OperacionesIdempotentes;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_OperacionesIdempotentes_IdLicencia_Tipo_ClaveIdempotencia' AND object_id = OBJECT_ID(N'dbo.OperacionesIdempotentes'))
   AND OBJECT_ID(N'dbo.OperacionesIdempotentes', N'U') IS NOT NULL
    CREATE UNIQUE INDEX UX_OperacionesIdempotentes_IdLicencia_Tipo_ClaveIdempotencia ON dbo.OperacionesIdempotentes(IdLicencia, Tipo, ClaveIdempotencia);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OperacionesIdempotentes_IdLicencia' AND object_id = OBJECT_ID(N'dbo.OperacionesIdempotentes'))
   AND OBJECT_ID(N'dbo.OperacionesIdempotentes', N'U') IS NOT NULL
    CREATE INDEX IX_OperacionesIdempotentes_IdLicencia ON dbo.OperacionesIdempotentes(IdLicencia);
GO

/* 11. Plan Gratuito "Campo Único": marca de licencia autoservicio.
   Las licencias existentes y las creadas por administración quedan en 0
   (sin límites de este plan). */
IF COL_LENGTH('dbo.Licencias', 'EsPlanGratuito') IS NULL
    ALTER TABLE dbo.Licencias
        ADD EsPlanGratuito BIT NOT NULL CONSTRAINT DF_Licencias_EsPlanGratuito DEFAULT(0);
GO

/* 12. Margen y rentabilidad del cierre de campaña (snapshot con PrecioGrano).
   Columnas nullable/default seguras para reportes históricos existentes. */
IF COL_LENGTH('dbo.ReporteCierreCampania', 'MargenBrutoARS') IS NULL
    ALTER TABLE dbo.ReporteCierreCampania ADD MargenBrutoARS DECIMAL(18,2) NULL;
GO

IF COL_LENGTH('dbo.ReporteCierreCampania', 'MargenBrutoUSD') IS NULL
    ALTER TABLE dbo.ReporteCierreCampania ADD MargenBrutoUSD DECIMAL(18,2) NULL;
GO

IF COL_LENGTH('dbo.ReporteCierreCampania', 'RentabilidadProyectada') IS NULL
    ALTER TABLE dbo.ReporteCierreCampania ADD RentabilidadProyectada DECIMAL(18,2) NULL;
GO

IF COL_LENGTH('dbo.ReporteCierreCampania', 'PrecioConfigurado') IS NULL
    ALTER TABLE dbo.ReporteCierreCampania
        ADD PrecioConfigurado BIT NOT NULL CONSTRAINT DF_ReporteCierreCampania_PrecioConfigurado DEFAULT(0);
GO

IF COL_LENGTH('dbo.ReporteCierreCampania', 'MargenDisponible') IS NULL
    ALTER TABLE dbo.ReporteCierreCampania
        ADD MargenDisponible BIT NOT NULL CONSTRAINT DF_ReporteCierreCampania_MargenDisponible DEFAULT(0);
GO

IF COL_LENGTH('dbo.ReporteCierreCampania', 'MensajeMargen') IS NULL
    ALTER TABLE dbo.ReporteCierreCampania ADD MensajeMargen NVARCHAR(300) NULL;
GO

/* 13. Un único reporte de cierre por campaña. Antes de crear el índice se
   conserva el reporte más reciente por campaña si existieran duplicados
   históricos. Se omite en esquemas mínimos de pruebas que no tienen IdCampania. */
IF COL_LENGTH('dbo.ReporteCierreCampania', 'IdCampania') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_ReporteCierreCampania_IdCampania' AND object_id = OBJECT_ID(N'dbo.ReporteCierreCampania'))
BEGIN
    EXEC(N'
        DELETE r
        FROM dbo.ReporteCierreCampania r
        INNER JOIN (
            SELECT Id, ROW_NUMBER() OVER (PARTITION BY IdCampania ORDER BY Id DESC) AS rn
            FROM dbo.ReporteCierreCampania
        ) duplicados ON duplicados.Id = r.Id
        WHERE duplicados.rn > 1;

        CREATE UNIQUE INDEX UX_ReporteCierreCampania_IdCampania ON dbo.ReporteCierreCampania(IdCampania);
    ');
END
GO

PRINT 'Migración incremental aplicada. Continuar con fks_compuestas.sql y rls_multitenancy.sql.';
