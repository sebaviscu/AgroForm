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

/* 14. Planes comerciales, suscripciones Mercado Pago y pagos recurrentes (Fase 1). */
IF OBJECT_ID(N'dbo.PlanesLicencia', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.PlanesLicencia (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        Codigo NVARCHAR(40) NOT NULL,
        Nombre NVARCHAR(100) NOT NULL,
        Descripcion NVARCHAR(500) NULL,
        PrecioMensual DECIMAL(18,2) NOT NULL DEFAULT 0,
        PeriodicidadMeses INT NOT NULL DEFAULT 1,
        DiasPrueba INT NOT NULL DEFAULT 0,
        MaxCampos INT NULL,
        MaxHectareas DECIMAL(10,2) NULL,
        MaxLotes INT NULL,
        MaxUsuarios INT NULL,
        MaxCampanias INT NULL,
        MaxPdfPorCampania INT NULL,
        PermiteMarcaAsesor BIT NOT NULL DEFAULT 0,
        PermiteSatelite BIT NOT NULL DEFAULT 0,
        PermiteIA BIT NOT NULL DEFAULT 0,
        Activo BIT NOT NULL DEFAULT 1,
        Orden INT NOT NULL DEFAULT 0,
        MercadoPagoPreapprovalPlanId NVARCHAR(100) NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_PlanesLicencia_Codigo' AND object_id = OBJECT_ID(N'dbo.PlanesLicencia'))
   AND OBJECT_ID(N'dbo.PlanesLicencia', N'U') IS NOT NULL
    CREATE UNIQUE INDEX UX_PlanesLicencia_Codigo ON dbo.PlanesLicencia(Codigo);
GO

/* 14.1 Flags de capacidades de plan (satélite/IA): columnas idempotentes + backfill.
   Si la columna ya existe no se tocan valores personalizados desde SuperAdmin. */
IF OBJECT_ID(N'dbo.PlanesLicencia', N'U') IS NOT NULL
   AND COL_LENGTH('dbo.PlanesLicencia', 'PermiteSatelite') IS NULL
BEGIN
    ALTER TABLE dbo.PlanesLicencia ADD PermiteSatelite BIT NOT NULL CONSTRAINT DF_PlanesLicencia_PermiteSatelite DEFAULT 0;
    EXEC(N'UPDATE dbo.PlanesLicencia SET PermiteSatelite = 1 WHERE Codigo IN (N''Premium'', N''AsesorEmpresa'');');
    EXEC(N'UPDATE dbo.PlanesLicencia SET PermiteSatelite = 0 WHERE Codigo = N''Gratuito'';');
END
GO

IF OBJECT_ID(N'dbo.PlanesLicencia', N'U') IS NOT NULL
   AND COL_LENGTH('dbo.PlanesLicencia', 'PermiteIA') IS NULL
BEGIN
    ALTER TABLE dbo.PlanesLicencia ADD PermiteIA BIT NOT NULL CONSTRAINT DF_PlanesLicencia_PermiteIA DEFAULT 0;
    EXEC(N'UPDATE dbo.PlanesLicencia SET PermiteIA = 1 WHERE Codigo IN (N''Premium'', N''AsesorEmpresa'');');
    EXEC(N'UPDATE dbo.PlanesLicencia SET PermiteIA = 0 WHERE Codigo = N''Gratuito'';');
END
GO

IF COL_LENGTH('dbo.Licencias', 'IdPlan') IS NULL
    ALTER TABLE dbo.Licencias ADD IdPlan INT NULL;
GO

IF OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL
   AND OBJECT_ID(N'dbo.PlanesLicencia', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_Licencias_PlanesLicencia')
BEGIN
    ALTER TABLE dbo.Licencias WITH CHECK
        ADD CONSTRAINT FK_Licencias_PlanesLicencia FOREIGN KEY (IdPlan)
        REFERENCES dbo.PlanesLicencia(Id) ON DELETE SET NULL;
END
GO

IF OBJECT_ID(N'dbo.SuscripcionesMercadoPago', N'U') IS NULL
   AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.SuscripcionesMercadoPago (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        IdPlan INT NULL,
        PreapprovalId NVARCHAR(100) NOT NULL,
        PreapprovalPlanId NVARCHAR(100) NULL,
        ExternalReference NVARCHAR(150) NOT NULL,
        Estado NVARCHAR(30) NOT NULL DEFAULT 'pending',
        Monto DECIMAL(18,2) NOT NULL DEFAULT 0,
        Moneda NVARCHAR(3) NOT NULL DEFAULT 'ARS',
        FrecuenciaMeses INT NOT NULL DEFAULT 1,
        FechaInicio DATETIME NULL,
        FechaFinPeriodo DATETIME NULL,
        FechaProximoPago DATETIME NULL,
        GraciaHasta DATETIME NULL,
        PayerEmail NVARCHAR(256) NULL,
        Motivo NVARCHAR(300) NULL,
        FechaCancelacion DATETIME NULL,
        FechaPausa DATETIME NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_SuscripcionesMercadoPago_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE,
        CONSTRAINT FK_SuscripcionesMercadoPago_PlanesLicencia FOREIGN KEY (IdPlan)
            REFERENCES dbo.PlanesLicencia(Id) ON DELETE SET NULL
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_SuscripcionesMercadoPago_PreapprovalId' AND object_id = OBJECT_ID(N'dbo.SuscripcionesMercadoPago'))
   AND OBJECT_ID(N'dbo.SuscripcionesMercadoPago', N'U') IS NOT NULL
    CREATE UNIQUE INDEX UX_SuscripcionesMercadoPago_PreapprovalId ON dbo.SuscripcionesMercadoPago(PreapprovalId);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_SuscripcionesMercadoPago_ExternalReference' AND object_id = OBJECT_ID(N'dbo.SuscripcionesMercadoPago'))
   AND OBJECT_ID(N'dbo.SuscripcionesMercadoPago', N'U') IS NOT NULL
    CREATE UNIQUE INDEX UX_SuscripcionesMercadoPago_ExternalReference ON dbo.SuscripcionesMercadoPago(ExternalReference);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SuscripcionesMercadoPago_IdLicencia' AND object_id = OBJECT_ID(N'dbo.SuscripcionesMercadoPago'))
   AND OBJECT_ID(N'dbo.SuscripcionesMercadoPago', N'U') IS NOT NULL
    CREATE INDEX IX_SuscripcionesMercadoPago_IdLicencia ON dbo.SuscripcionesMercadoPago(IdLicencia);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SuscripcionesMercadoPago_IdLicencia_Estado' AND object_id = OBJECT_ID(N'dbo.SuscripcionesMercadoPago'))
   AND OBJECT_ID(N'dbo.SuscripcionesMercadoPago', N'U') IS NOT NULL
    CREATE INDEX IX_SuscripcionesMercadoPago_IdLicencia_Estado ON dbo.SuscripcionesMercadoPago(IdLicencia, Estado);
GO

IF OBJECT_ID(N'dbo.PagosSuscripcion', N'U') IS NULL
   AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.PagosSuscripcion (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        IdSuscripcion INT NULL,
        PreapprovalId NVARCHAR(100) NULL,
        MpPaymentId NVARCHAR(100) NOT NULL,
        ExternalReference NVARCHAR(150) NULL,
        Estado NVARCHAR(30) NOT NULL DEFAULT 'pending',
        Importe DECIMAL(18,2) NOT NULL DEFAULT 0,
        Neto DECIMAL(18,2) NULL,
        Comision DECIMAL(18,2) NULL,
        Moneda NVARCHAR(3) NOT NULL DEFAULT 'ARS',
        FechaPago DATETIME NULL,
        FechaAcreditacion DATETIME NULL,
        PeriodoDesde DATETIME NULL,
        PeriodoHasta DATETIME NULL,
        Motivo NVARCHAR(300) NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_PagosSuscripcion_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE,
        CONSTRAINT FK_PagosSuscripcion_Suscripciones FOREIGN KEY (IdSuscripcion)
            REFERENCES dbo.SuscripcionesMercadoPago(Id) ON DELETE NO ACTION
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_PagosSuscripcion_MpPaymentId' AND object_id = OBJECT_ID(N'dbo.PagosSuscripcion'))
   AND OBJECT_ID(N'dbo.PagosSuscripcion', N'U') IS NOT NULL
    CREATE UNIQUE INDEX UX_PagosSuscripcion_MpPaymentId ON dbo.PagosSuscripcion(MpPaymentId);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_PagosSuscripcion_IdLicencia' AND object_id = OBJECT_ID(N'dbo.PagosSuscripcion'))
   AND OBJECT_ID(N'dbo.PagosSuscripcion', N'U') IS NOT NULL
    CREATE INDEX IX_PagosSuscripcion_IdLicencia ON dbo.PagosSuscripcion(IdLicencia);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_PagosSuscripcion_IdSuscripcion' AND object_id = OBJECT_ID(N'dbo.PagosSuscripcion'))
   AND OBJECT_ID(N'dbo.PagosSuscripcion', N'U') IS NOT NULL
    CREATE INDEX IX_PagosSuscripcion_IdSuscripcion ON dbo.PagosSuscripcion(IdSuscripcion);
GO

IF OBJECT_ID(N'dbo.EventosWebhookMercadoPago', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.EventosWebhookMercadoPago (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        EventKey NVARCHAR(128) NOT NULL,
        Tipo NVARCHAR(60) NOT NULL,
        ResourceId NVARCHAR(100) NULL,
        Payload NVARCHAR(MAX) NULL,
        Procesado BIT NOT NULL DEFAULT 0,
        Error NVARCHAR(500) NULL,
        FechaRecepcion DATETIME2 NOT NULL DEFAULT GETUTCDATE(),
        FechaProcesamiento DATETIME2 NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_EventosWebhookMercadoPago_EventKey' AND object_id = OBJECT_ID(N'dbo.EventosWebhookMercadoPago'))
   AND OBJECT_ID(N'dbo.EventosWebhookMercadoPago', N'U') IS NOT NULL
    CREATE UNIQUE INDEX UX_EventosWebhookMercadoPago_EventKey ON dbo.EventosWebhookMercadoPago(EventKey);
GO

IF OBJECT_ID(N'dbo.PlanesLicencia', N'U') IS NOT NULL
BEGIN
    IF NOT EXISTS (SELECT 1 FROM dbo.PlanesLicencia WHERE Codigo = N'Gratuito')
        INSERT INTO dbo.PlanesLicencia (Codigo, Nombre, Descripcion, PrecioMensual, PeriodicidadMeses, DiasPrueba,
            MaxCampos, MaxHectareas, MaxLotes, MaxUsuarios, MaxCampanias, MaxPdfPorCampania, PermiteMarcaAsesor, PermiteSatelite, PermiteIA, Activo, Orden)
        VALUES (N'Gratuito', N'Gratuito', N'Plan gratuito Campo Único: 1 campo, hasta 200 ha, 10 lotes, 1 usuario y 1 campaña.',
            0, 1, 0, 1, 200, 10, 1, 1, 1, 0, 0, 0, 1, 1);

    IF NOT EXISTS (SELECT 1 FROM dbo.PlanesLicencia WHERE Codigo = N'Premium')
        INSERT INTO dbo.PlanesLicencia (Codigo, Nombre, Descripcion, PrecioMensual, PeriodicidadMeses, DiasPrueba,
            MaxCampos, MaxHectareas, MaxLotes, MaxUsuarios, MaxCampanias, MaxPdfPorCampania, PermiteMarcaAsesor, PermiteSatelite, PermiteIA, Activo, Orden)
        VALUES (N'Premium', N'Premium', N'Plan Premium para productores: sin límites del plan gratuito y marca del asesor.',
            29900, 1, 30, NULL, NULL, NULL, NULL, NULL, NULL, 1, 1, 1, 1, 2);

    IF NOT EXISTS (SELECT 1 FROM dbo.PlanesLicencia WHERE Codigo = N'AsesorEmpresa')
        INSERT INTO dbo.PlanesLicencia (Codigo, Nombre, Descripcion, PrecioMensual, PeriodicidadMeses, DiasPrueba,
            MaxCampos, MaxHectareas, MaxLotes, MaxUsuarios, MaxCampanias, MaxPdfPorCampania, PermiteMarcaAsesor, PermiteSatelite, PermiteIA, Activo, Orden)
        VALUES (N'AsesorEmpresa', N'Asesor/Empresa', N'Plan Asesor/Empresa para agronomías, asesores y equipos.',
            59900, 1, 30, NULL, NULL, NULL, NULL, NULL, NULL, 1, 1, 1, 1, 3);

    /* Backfill: licencias gratuitas existentes apuntan al plan Gratuito. */
    UPDATE l
       SET l.IdPlan = p.Id
      FROM dbo.Licencias l
      CROSS JOIN dbo.PlanesLicencia p
     WHERE l.IdPlan IS NULL
       AND l.EsPlanGratuito = 1
       AND p.Codigo = N'Gratuito';
END
GO

/* Ola 2: columnas de consumo de stock en labores */
IF OBJECT_ID(N'dbo.Siembras', N'U') IS NOT NULL AND COL_LENGTH('dbo.Siembras', 'IdProductoStock') IS NULL
    ALTER TABLE dbo.Siembras ADD IdProductoStock INT NULL;
GO
IF OBJECT_ID(N'dbo.Siembras', N'U') IS NOT NULL AND COL_LENGTH('dbo.Siembras', 'CantidadProductoStock') IS NULL
    ALTER TABLE dbo.Siembras ADD CantidadProductoStock DECIMAL(18,4) NULL;
GO
IF OBJECT_ID(N'dbo.Siembras', N'U') IS NOT NULL AND COL_LENGTH('dbo.Siembras', 'IdDepositoStock') IS NULL
    ALTER TABLE dbo.Siembras ADD IdDepositoStock INT NULL;
GO
IF OBJECT_ID(N'dbo.Fertilizaciones', N'U') IS NOT NULL AND COL_LENGTH('dbo.Fertilizaciones', 'IdProductoStock') IS NULL
    ALTER TABLE dbo.Fertilizaciones ADD IdProductoStock INT NULL;
GO
IF OBJECT_ID(N'dbo.Fertilizaciones', N'U') IS NOT NULL AND COL_LENGTH('dbo.Fertilizaciones', 'CantidadProductoStock') IS NULL
    ALTER TABLE dbo.Fertilizaciones ADD CantidadProductoStock DECIMAL(18,4) NULL;
GO
IF OBJECT_ID(N'dbo.Fertilizaciones', N'U') IS NOT NULL AND COL_LENGTH('dbo.Fertilizaciones', 'IdDepositoStock') IS NULL
    ALTER TABLE dbo.Fertilizaciones ADD IdDepositoStock INT NULL;
GO
IF OBJECT_ID(N'dbo.Pulverizaciones', N'U') IS NOT NULL AND COL_LENGTH('dbo.Pulverizaciones', 'IdProductoStock') IS NULL
    ALTER TABLE dbo.Pulverizaciones ADD IdProductoStock INT NULL;
GO
IF OBJECT_ID(N'dbo.Pulverizaciones', N'U') IS NOT NULL AND COL_LENGTH('dbo.Pulverizaciones', 'CantidadProductoStock') IS NULL
    ALTER TABLE dbo.Pulverizaciones ADD CantidadProductoStock DECIMAL(18,4) NULL;
GO
IF OBJECT_ID(N'dbo.Pulverizaciones', N'U') IS NOT NULL AND COL_LENGTH('dbo.Pulverizaciones', 'IdDepositoStock') IS NULL
    ALTER TABLE dbo.Pulverizaciones ADD IdDepositoStock INT NULL;
GO

/* Ola 2: depósitos, productos, stock, movimientos y compras */
IF OBJECT_ID(N'dbo.Depositos', N'U') IS NULL AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.Depositos (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        Nombre NVARCHAR(150) NOT NULL,
        Direccion NVARCHAR(250) NULL,
        Observacion NVARCHAR(500) NULL,
        Activo BIT NOT NULL CONSTRAINT DF_Depositos_Activo DEFAULT 1,
        EsPredeterminado BIT NOT NULL CONSTRAINT DF_Depositos_EsPredeterminado DEFAULT 0,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_Depositos_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE
    );
END
GO

IF OBJECT_ID(N'dbo.Depositos', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Depositos_IdLicencia' AND object_id = OBJECT_ID(N'dbo.Depositos'))
    CREATE INDEX IX_Depositos_IdLicencia ON dbo.Depositos(IdLicencia);
GO
IF OBJECT_ID(N'dbo.Depositos', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_Depositos_IdLicencia_Predeterminado' AND object_id = OBJECT_ID(N'dbo.Depositos'))
    CREATE UNIQUE INDEX UX_Depositos_IdLicencia_Predeterminado ON dbo.Depositos(IdLicencia) WHERE EsPredeterminado = 1;
GO

IF OBJECT_ID(N'dbo.Productos', N'U') IS NULL AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.UnidadesMedida', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.Catalogos', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.Productos (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        Nombre NVARCHAR(150) NOT NULL,
        Tipo INT NOT NULL CONSTRAINT DF_Productos_Tipo DEFAULT 99,
        IdUnidadMedida INT NULL,
        IdCatalogo INT NULL,
        StockMinimo DECIMAL(18,4) NULL,
        CostoReferencia DECIMAL(18,4) NULL,
        Observacion NVARCHAR(500) NULL,
        Activo BIT NOT NULL CONSTRAINT DF_Productos_Activo DEFAULT 1,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_Productos_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE,
        CONSTRAINT FK_Productos_UnidadesMedida FOREIGN KEY (IdUnidadMedida)
            REFERENCES dbo.UnidadesMedida(Id) ON DELETE NO ACTION,
        CONSTRAINT FK_Productos_Catalogos FOREIGN KEY (IdCatalogo)
            REFERENCES dbo.Catalogos(Id) ON DELETE NO ACTION
    );
END
GO

IF OBJECT_ID(N'dbo.Productos', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Productos_IdLicencia' AND object_id = OBJECT_ID(N'dbo.Productos'))
    CREATE INDEX IX_Productos_IdLicencia ON dbo.Productos(IdLicencia);
GO
IF OBJECT_ID(N'dbo.Productos', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Productos_IdUnidadMedida' AND object_id = OBJECT_ID(N'dbo.Productos'))
    CREATE INDEX IX_Productos_IdUnidadMedida ON dbo.Productos(IdUnidadMedida);
GO
IF OBJECT_ID(N'dbo.Productos', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Productos_IdCatalogo' AND object_id = OBJECT_ID(N'dbo.Productos'))
    CREATE INDEX IX_Productos_IdCatalogo ON dbo.Productos(IdCatalogo);
GO

IF OBJECT_ID(N'dbo.StockProductoDeposito', N'U') IS NULL AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.Productos', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.Depositos', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.StockProductoDeposito (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        IdProducto INT NOT NULL,
        IdDeposito INT NOT NULL,
        Cantidad DECIMAL(18,4) NOT NULL CONSTRAINT DF_StockProductoDeposito_Cantidad DEFAULT 0,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_StockProductoDeposito_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE,
        CONSTRAINT FK_StockProductoDeposito_Productos FOREIGN KEY (IdProducto)
            REFERENCES dbo.Productos(Id) ON DELETE NO ACTION,
        CONSTRAINT FK_StockProductoDeposito_Depositos FOREIGN KEY (IdDeposito)
            REFERENCES dbo.Depositos(Id) ON DELETE NO ACTION
    );
END
GO

IF OBJECT_ID(N'dbo.StockProductoDeposito', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_StockProductoDeposito_IdLicencia_IdProducto_IdDeposito' AND object_id = OBJECT_ID(N'dbo.StockProductoDeposito'))
    CREATE UNIQUE INDEX UX_StockProductoDeposito_IdLicencia_IdProducto_IdDeposito
        ON dbo.StockProductoDeposito(IdLicencia, IdProducto, IdDeposito);
GO
IF OBJECT_ID(N'dbo.StockProductoDeposito', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_StockProductoDeposito_IdLicencia' AND object_id = OBJECT_ID(N'dbo.StockProductoDeposito'))
    CREATE INDEX IX_StockProductoDeposito_IdLicencia ON dbo.StockProductoDeposito(IdLicencia);
GO
IF OBJECT_ID(N'dbo.StockProductoDeposito', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_StockProductoDeposito_IdProducto' AND object_id = OBJECT_ID(N'dbo.StockProductoDeposito'))
    CREATE INDEX IX_StockProductoDeposito_IdProducto ON dbo.StockProductoDeposito(IdProducto);
GO
IF OBJECT_ID(N'dbo.StockProductoDeposito', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_StockProductoDeposito_IdDeposito' AND object_id = OBJECT_ID(N'dbo.StockProductoDeposito'))
    CREATE INDEX IX_StockProductoDeposito_IdDeposito ON dbo.StockProductoDeposito(IdDeposito);
GO

IF OBJECT_ID(N'dbo.MovimientosStock', N'U') IS NULL AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.Productos', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.Depositos', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.Monedas', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.Campanias', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.MovimientosStock (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        IdProducto INT NOT NULL,
        IdDeposito INT NOT NULL,
        Tipo INT NOT NULL,
        Cantidad DECIMAL(18,4) NOT NULL,
        CostoUnitario DECIMAL(18,4) NULL,
        CostoTotal DECIMAL(18,4) NULL,
        IdMoneda INT NOT NULL,
        IdCampania INT NOT NULL,
        IdLabor INT NULL,
        IdTipoActividad INT NULL,
        IdCompraProducto INT NULL,
        IdCompraProductoDetalle INT NULL,
        Observacion NVARCHAR(500) NULL,
        Fecha DATE NOT NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_MovimientosStock_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE,
        CONSTRAINT FK_MovimientosStock_Productos FOREIGN KEY (IdProducto)
            REFERENCES dbo.Productos(Id) ON DELETE NO ACTION,
        CONSTRAINT FK_MovimientosStock_Depositos FOREIGN KEY (IdDeposito)
            REFERENCES dbo.Depositos(Id) ON DELETE NO ACTION,
        CONSTRAINT FK_MovimientosStock_Monedas FOREIGN KEY (IdMoneda)
            REFERENCES dbo.Monedas(Id) ON DELETE NO ACTION,
        CONSTRAINT FK_MovimientosStock_Campanias FOREIGN KEY (IdCampania)
            REFERENCES dbo.Campanias(Id) ON DELETE NO ACTION
    );
END
GO

IF OBJECT_ID(N'dbo.MovimientosStock', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MovimientosStock_IdLicencia' AND object_id = OBJECT_ID(N'dbo.MovimientosStock'))
    CREATE INDEX IX_MovimientosStock_IdLicencia ON dbo.MovimientosStock(IdLicencia);
GO
IF OBJECT_ID(N'dbo.MovimientosStock', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MovimientosStock_IdLicencia_IdCampania' AND object_id = OBJECT_ID(N'dbo.MovimientosStock'))
    CREATE INDEX IX_MovimientosStock_IdLicencia_IdCampania ON dbo.MovimientosStock(IdLicencia, IdCampania);
GO
IF OBJECT_ID(N'dbo.MovimientosStock', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MovimientosStock_IdProducto_IdDeposito' AND object_id = OBJECT_ID(N'dbo.MovimientosStock'))
    CREATE INDEX IX_MovimientosStock_IdProducto_IdDeposito ON dbo.MovimientosStock(IdProducto, IdDeposito);
GO
IF OBJECT_ID(N'dbo.MovimientosStock', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MovimientosStock_IdLabor' AND object_id = OBJECT_ID(N'dbo.MovimientosStock'))
    CREATE INDEX IX_MovimientosStock_IdLabor ON dbo.MovimientosStock(IdLabor);
GO

IF OBJECT_ID(N'dbo.ComprasProducto', N'U') IS NULL AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.Monedas', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.Campanias', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.Depositos', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.Gastos', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.ComprasProducto (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        Fecha DATE NOT NULL,
        Proveedor NVARCHAR(200) NULL,
        NumeroComprobante NVARCHAR(100) NULL,
        Observacion NVARCHAR(500) NULL,
        Total DECIMAL(18,4) NOT NULL CONSTRAINT DF_ComprasProducto_Total DEFAULT 0,
        TotalARS DECIMAL(18,4) NOT NULL CONSTRAINT DF_ComprasProducto_TotalARS DEFAULT 0,
        TotalUSD DECIMAL(18,4) NOT NULL CONSTRAINT DF_ComprasProducto_TotalUSD DEFAULT 0,
        IdMoneda INT NOT NULL,
        IdCampania INT NOT NULL,
        IdDeposito INT NOT NULL,
        IdGasto INT NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_ComprasProducto_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE,
        CONSTRAINT FK_ComprasProducto_Monedas FOREIGN KEY (IdMoneda)
            REFERENCES dbo.Monedas(Id) ON DELETE NO ACTION,
        CONSTRAINT FK_ComprasProducto_Campanias FOREIGN KEY (IdCampania)
            REFERENCES dbo.Campanias(Id) ON DELETE NO ACTION,
        CONSTRAINT FK_ComprasProducto_Depositos FOREIGN KEY (IdDeposito)
            REFERENCES dbo.Depositos(Id) ON DELETE NO ACTION,
        CONSTRAINT FK_ComprasProducto_Gastos FOREIGN KEY (IdGasto)
            REFERENCES dbo.Gastos(Id) ON DELETE NO ACTION
    );
END
GO

IF OBJECT_ID(N'dbo.ComprasProducto', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ComprasProducto_IdLicencia' AND object_id = OBJECT_ID(N'dbo.ComprasProducto'))
    CREATE INDEX IX_ComprasProducto_IdLicencia ON dbo.ComprasProducto(IdLicencia);
GO
IF OBJECT_ID(N'dbo.ComprasProducto', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ComprasProducto_IdLicencia_IdCampania' AND object_id = OBJECT_ID(N'dbo.ComprasProducto'))
    CREATE INDEX IX_ComprasProducto_IdLicencia_IdCampania ON dbo.ComprasProducto(IdLicencia, IdCampania);
GO
IF OBJECT_ID(N'dbo.ComprasProducto', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ComprasProducto_IdGasto' AND object_id = OBJECT_ID(N'dbo.ComprasProducto'))
    CREATE INDEX IX_ComprasProducto_IdGasto ON dbo.ComprasProducto(IdGasto);
GO

IF OBJECT_ID(N'dbo.CompraProductoDetalle', N'U') IS NULL AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.ComprasProducto', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.Productos', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.CompraProductoDetalle (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        IdCompraProducto INT NOT NULL,
        IdProducto INT NOT NULL,
        Cantidad DECIMAL(18,4) NOT NULL,
        PrecioUnitario DECIMAL(18,4) NOT NULL,
        Subtotal DECIMAL(18,4) NOT NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_CompraProductoDetalle_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE,
        CONSTRAINT FK_CompraProductoDetalle_ComprasProducto FOREIGN KEY (IdCompraProducto)
            REFERENCES dbo.ComprasProducto(Id) ON DELETE NO ACTION,
        CONSTRAINT FK_CompraProductoDetalle_Productos FOREIGN KEY (IdProducto)
            REFERENCES dbo.Productos(Id) ON DELETE NO ACTION
    );
END
GO

IF OBJECT_ID(N'dbo.CompraProductoDetalle', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CompraProductoDetalle_IdLicencia' AND object_id = OBJECT_ID(N'dbo.CompraProductoDetalle'))
    CREATE INDEX IX_CompraProductoDetalle_IdLicencia ON dbo.CompraProductoDetalle(IdLicencia);
GO
IF OBJECT_ID(N'dbo.CompraProductoDetalle', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CompraProductoDetalle_IdCompraProducto' AND object_id = OBJECT_ID(N'dbo.CompraProductoDetalle'))
    CREATE INDEX IX_CompraProductoDetalle_IdCompraProducto ON dbo.CompraProductoDetalle(IdCompraProducto);
GO
IF OBJECT_ID(N'dbo.CompraProductoDetalle', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CompraProductoDetalle_IdProducto' AND object_id = OBJECT_ID(N'dbo.CompraProductoDetalle'))
    CREATE INDEX IX_CompraProductoDetalle_IdProducto ON dbo.CompraProductoDetalle(IdProducto);
GO

IF OBJECT_ID(N'dbo.ComprasProducto', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.MovimientosStock', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_MovimientosStock_ComprasProducto')
    ALTER TABLE dbo.MovimientosStock WITH CHECK ADD CONSTRAINT FK_MovimientosStock_ComprasProducto
        FOREIGN KEY (IdCompraProducto) REFERENCES dbo.ComprasProducto(Id) ON DELETE NO ACTION;
GO
IF OBJECT_ID(N'dbo.CompraProductoDetalle', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.MovimientosStock', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_MovimientosStock_CompraProductoDetalle')
    ALTER TABLE dbo.MovimientosStock WITH CHECK ADD CONSTRAINT FK_MovimientosStock_CompraProductoDetalle
        FOREIGN KEY (IdCompraProductoDetalle) REFERENCES dbo.CompraProductoDetalle(Id) ON DELETE NO ACTION;
GO

PRINT 'Migración incremental aplicada (incluye planes, suscripciones y stock). Continuar con fks_compuestas.sql y rls_multitenancy.sql.';

-- ============================================================
-- OLA 3/4: ventas de grano, precios de mercado, portal público,
-- notas de licencia y auditoría SuperAdmin (idempotente)
-- ============================================================
IF COL_LENGTH('dbo.ReporteCierreCampania', 'ToneladasVendidas') IS NULL
    ALTER TABLE dbo.ReporteCierreCampania ADD ToneladasVendidas DECIMAL(18,2) NOT NULL CONSTRAINT DF_ReporteCierreCampania_ToneladasVendidas DEFAULT(0);
IF COL_LENGTH('dbo.ReporteCierreCampania', 'CantidadVentas') IS NULL
    ALTER TABLE dbo.ReporteCierreCampania ADD CantidadVentas INT NOT NULL CONSTRAINT DF_ReporteCierreCampania_CantidadVentas DEFAULT(0);
IF COL_LENGTH('dbo.ReporteCierreCampania', 'IngresoRealARS') IS NULL
    ALTER TABLE dbo.ReporteCierreCampania ADD IngresoRealARS DECIMAL(18,2) NULL;
IF COL_LENGTH('dbo.ReporteCierreCampania', 'IngresoRealUSD') IS NULL
    ALTER TABLE dbo.ReporteCierreCampania ADD IngresoRealUSD DECIMAL(18,2) NULL;
IF COL_LENGTH('dbo.ReporteCierreCampania', 'MargenRealARS') IS NULL
    ALTER TABLE dbo.ReporteCierreCampania ADD MargenRealARS DECIMAL(18,2) NULL;
IF COL_LENGTH('dbo.ReporteCierreCampania', 'MargenRealUSD') IS NULL
    ALTER TABLE dbo.ReporteCierreCampania ADD MargenRealUSD DECIMAL(18,2) NULL;
IF COL_LENGTH('dbo.ReporteCierreCampania', 'RentabilidadReal') IS NULL
    ALTER TABLE dbo.ReporteCierreCampania ADD RentabilidadReal DECIMAL(18,2) NULL;
GO

IF OBJECT_ID(N'dbo.PreciosMercadoGrano', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.PreciosMercadoGrano (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        Fecha DATE NOT NULL,
        Cultivo NVARCHAR(50) NOT NULL,
        Plaza NVARCHAR(50) NOT NULL CONSTRAINT DF_PreciosMercadoGrano_Plaza DEFAULT N'Rosario',
        PrecioARS DECIMAL(18,4) NULL,
        PrecioUSD DECIMAL(18,4) NULL,
        VariacionPct DECIMAL(18,4) NULL,
        TipoCambio DECIMAL(18,4) NULL,
        Fuente NVARCHAR(50) NOT NULL CONSTRAINT DF_PreciosMercadoGrano_Fuente DEFAULT N'granos.ar',
        FuentePrecios NVARCHAR(150) NULL,
        FetchedAt DATETIME NOT NULL,
        PayloadJson NVARCHAR(MAX) NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL
    );
END
GO
IF OBJECT_ID(N'dbo.PreciosMercadoGrano', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_PreciosMercadoGrano_Fecha_Cultivo_Plaza_Fuente' AND object_id = OBJECT_ID(N'dbo.PreciosMercadoGrano'))
    CREATE UNIQUE INDEX UX_PreciosMercadoGrano_Fecha_Cultivo_Plaza_Fuente ON dbo.PreciosMercadoGrano(Fecha, Cultivo, Plaza, Fuente);
GO
IF OBJECT_ID(N'dbo.PreciosMercadoGrano', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_PreciosMercadoGrano_Cultivo_Plaza' AND object_id = OBJECT_ID(N'dbo.PreciosMercadoGrano'))
    CREATE INDEX IX_PreciosMercadoGrano_Cultivo_Plaza ON dbo.PreciosMercadoGrano(Cultivo, Plaza);
GO

IF OBJECT_ID(N'dbo.VentasGrano', N'U') IS NULL AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.Campanias', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.Cultivos', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.Lotes', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.Monedas', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.VentasGrano (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        Fecha DATE NOT NULL,
        IdCampania INT NOT NULL,
        IdCultivo INT NOT NULL,
        IdLote INT NULL,
        Cantidad DECIMAL(18,4) NOT NULL,
        Unidad INT NOT NULL CONSTRAINT DF_VentasGrano_Unidad DEFAULT 1,
        CantidadToneladas DECIMAL(18,4) NOT NULL,
        PrecioTonelada DECIMAL(18,4) NOT NULL,
        TipoCambio DECIMAL(18,4) NOT NULL CONSTRAINT DF_VentasGrano_TipoCambio DEFAULT 1,
        PrecioToneladaARS DECIMAL(18,4) NOT NULL,
        PrecioToneladaUSD DECIMAL(18,4) NOT NULL,
        TotalARS DECIMAL(18,2) NOT NULL,
        TotalUSD DECIMAL(18,2) NOT NULL,
        IdMoneda INT NOT NULL,
        Comprador NVARCHAR(200) NULL,
        Observacion NVARCHAR(500) NULL,
        Anulada BIT NOT NULL CONSTRAINT DF_VentasGrano_Anulada DEFAULT 0,
        FechaAnulacion DATETIME NULL,
        MotivoAnulacion NVARCHAR(300) NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_VentasGrano_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE,
        CONSTRAINT FK_VentasGrano_Campanias FOREIGN KEY (IdCampania)
            REFERENCES dbo.Campanias(Id) ON DELETE NO ACTION,
        CONSTRAINT FK_VentasGrano_Cultivos FOREIGN KEY (IdCultivo)
            REFERENCES dbo.Cultivos(Id) ON DELETE NO ACTION,
        CONSTRAINT FK_VentasGrano_Lotes FOREIGN KEY (IdLote)
            REFERENCES dbo.Lotes(Id) ON DELETE NO ACTION,
        CONSTRAINT FK_VentasGrano_Monedas FOREIGN KEY (IdMoneda)
            REFERENCES dbo.Monedas(Id) ON DELETE NO ACTION
    );
END
GO
IF OBJECT_ID(N'dbo.VentasGrano', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_VentasGrano_IdLicencia' AND object_id = OBJECT_ID(N'dbo.VentasGrano'))
    CREATE INDEX IX_VentasGrano_IdLicencia ON dbo.VentasGrano(IdLicencia);
GO
IF OBJECT_ID(N'dbo.VentasGrano', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_VentasGrano_IdLicencia_IdCampania' AND object_id = OBJECT_ID(N'dbo.VentasGrano'))
    CREATE INDEX IX_VentasGrano_IdLicencia_IdCampania ON dbo.VentasGrano(IdLicencia, IdCampania);
GO
IF OBJECT_ID(N'dbo.VentasGrano', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_VentasGrano_IdCultivo' AND object_id = OBJECT_ID(N'dbo.VentasGrano'))
    CREATE INDEX IX_VentasGrano_IdCultivo ON dbo.VentasGrano(IdCultivo);
GO
IF OBJECT_ID(N'dbo.VentasGrano', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_VentasGrano_IdLote' AND object_id = OBJECT_ID(N'dbo.VentasGrano'))
    CREATE INDEX IX_VentasGrano_IdLote ON dbo.VentasGrano(IdLote);
GO

IF OBJECT_ID(N'dbo.EnlacesPortalPublico', N'U') IS NULL AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.Campanias', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.Campos', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.EnlacesPortalPublico (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        IdCampania INT NOT NULL,
        IdCampo INT NULL,
        TokenHash NVARCHAR(64) NOT NULL,
        FechaCreacion DATETIME NOT NULL,
        FechaExpiracion DATETIME NOT NULL,
        DiasVigencia INT NOT NULL CONSTRAINT DF_EnlacesPortalPublico_DiasVigencia DEFAULT 30,
        Revocado BIT NOT NULL CONSTRAINT DF_EnlacesPortalPublico_Revocado DEFAULT 0,
        FechaRevocacion DATETIME NULL,
        UltimoAcceso DATETIME NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_EnlacesPortalPublico_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE,
        CONSTRAINT FK_EnlacesPortalPublico_Campanias FOREIGN KEY (IdCampania)
            REFERENCES dbo.Campanias(Id) ON DELETE NO ACTION,
        CONSTRAINT FK_EnlacesPortalPublico_Campos FOREIGN KEY (IdCampo)
            REFERENCES dbo.Campos(Id) ON DELETE NO ACTION
    );
END
GO
IF OBJECT_ID(N'dbo.EnlacesPortalPublico', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_EnlacesPortalPublico_TokenHash' AND object_id = OBJECT_ID(N'dbo.EnlacesPortalPublico'))
    CREATE UNIQUE INDEX UX_EnlacesPortalPublico_TokenHash ON dbo.EnlacesPortalPublico(TokenHash);
GO
IF OBJECT_ID(N'dbo.EnlacesPortalPublico', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_EnlacesPortalPublico_IdLicencia' AND object_id = OBJECT_ID(N'dbo.EnlacesPortalPublico'))
    CREATE INDEX IX_EnlacesPortalPublico_IdLicencia ON dbo.EnlacesPortalPublico(IdLicencia);
GO
IF OBJECT_ID(N'dbo.EnlacesPortalPublico', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_EnlacesPortalPublico_IdLicencia_IdCampania' AND object_id = OBJECT_ID(N'dbo.EnlacesPortalPublico'))
    CREATE INDEX IX_EnlacesPortalPublico_IdLicencia_IdCampania ON dbo.EnlacesPortalPublico(IdLicencia, IdCampania);
GO

IF OBJECT_ID(N'dbo.NotasLicencia', N'U') IS NULL AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.NotasLicencia (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        Contenido NVARCHAR(2000) NOT NULL,
        Importante BIT NOT NULL CONSTRAINT DF_NotasLicencia_Importante DEFAULT 0,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_NotasLicencia_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE
    );
END
GO
IF OBJECT_ID(N'dbo.NotasLicencia', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_NotasLicencia_IdLicencia' AND object_id = OBJECT_ID(N'dbo.NotasLicencia'))
    CREATE INDEX IX_NotasLicencia_IdLicencia ON dbo.NotasLicencia(IdLicencia);
GO

IF OBJECT_ID(N'dbo.AuditoriaAdmin', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.AuditoriaAdmin (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicenciaAfectada INT NULL,
        Accion NVARCHAR(100) NOT NULL,
        Detalle NVARCHAR(2000) NULL,
        Usuario NVARCHAR(150) NULL,
        Fecha DATETIME NOT NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL
    );
END
GO
IF OBJECT_ID(N'dbo.AuditoriaAdmin', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AuditoriaAdmin_IdLicenciaAfectada' AND object_id = OBJECT_ID(N'dbo.AuditoriaAdmin'))
    CREATE INDEX IX_AuditoriaAdmin_IdLicenciaAfectada ON dbo.AuditoriaAdmin(IdLicenciaAfectada);
GO
IF OBJECT_ID(N'dbo.AuditoriaAdmin', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AuditoriaAdmin_Fecha' AND object_id = OBJECT_ID(N'dbo.AuditoriaAdmin'))
    CREATE INDEX IX_AuditoriaAdmin_Fecha ON dbo.AuditoriaAdmin(Fecha);
GO

/* Ola 3: fotos opcionales por operación offline (AdjuntoOperacion).
   Tabla nueva: no requiere backfill y tolera reaplicaciones. */
IF OBJECT_ID(N'dbo.AdjuntoOperacion', N'U') IS NULL
   AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.AdjuntoOperacion (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        TipoEntidad NVARCHAR(20) NOT NULL,
        IdEntidad INT NOT NULL,
        NombreArchivo NVARCHAR(255) NOT NULL,
        ContentType NVARCHAR(100) NOT NULL,
        TamanoBytes INT NOT NULL,
        Contenido VARBINARY(MAX) NOT NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,

        CONSTRAINT FK_AdjuntoOperacion_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE
    );
END
GO

IF OBJECT_ID(N'dbo.AdjuntoOperacion', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_AdjuntoOperacion_IdLicencia_TipoEntidad_IdEntidad' AND object_id = OBJECT_ID(N'dbo.AdjuntoOperacion'))
    CREATE UNIQUE INDEX UX_AdjuntoOperacion_IdLicencia_TipoEntidad_IdEntidad
        ON dbo.AdjuntoOperacion(IdLicencia, TipoEntidad, IdEntidad);
GO

IF OBJECT_ID(N'dbo.AdjuntoOperacion', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AdjuntoOperacion_IdLicencia' AND object_id = OBJECT_ID(N'dbo.AdjuntoOperacion'))
    CREATE INDEX IX_AdjuntoOperacion_IdLicencia ON dbo.AdjuntoOperacion(IdLicencia);
GO

