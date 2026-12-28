/*
=====================================================================
Migración incremental para bases existentes (Fase 2, abril 2027).
No elimina la base. Ejecutar sobre una copia/backup y luego
fks_compuestas.sql + IX_indices.sql + rls_multitenancy.sql.
Es idempotente y puede ejecutarse después de los scripts de Fase 1.
=====================================================================
*/
USE AgroForm;
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

/* 1. Columnas nuevas en tablas existentes */

-- PlanesLicencia: capacidades y cupos de WhatsApp/IA (Fase 2, Ola 1).
IF OBJECT_ID(N'dbo.PlanesLicencia', N'U') IS NOT NULL
   AND COL_LENGTH('dbo.PlanesLicencia', 'PermiteWhatsApp') IS NULL
BEGIN
    ALTER TABLE dbo.PlanesLicencia
        ADD PermiteWhatsApp BIT NOT NULL CONSTRAINT DF_PlanesLicencia_PermiteWhatsApp DEFAULT 0;
    EXEC(N'UPDATE dbo.PlanesLicencia SET PermiteWhatsApp = 1 WHERE Codigo IN (N''Premium'', N''AsesorEmpresa'');');
    EXEC(N'UPDATE dbo.PlanesLicencia SET PermiteWhatsApp = 0 WHERE Codigo = N''Gratuito'';');
END
GO

IF OBJECT_ID(N'dbo.PlanesLicencia', N'U') IS NOT NULL
   AND COL_LENGTH('dbo.PlanesLicencia', 'CupoWhatsAppMes') IS NULL
BEGIN
    ALTER TABLE dbo.PlanesLicencia ADD CupoWhatsAppMes INT NULL;
    EXEC(N'UPDATE dbo.PlanesLicencia SET CupoWhatsAppMes = 30 WHERE Codigo = N''Premium'';');
    EXEC(N'UPDATE dbo.PlanesLicencia SET CupoWhatsAppMes = 100 WHERE Codigo = N''AsesorEmpresa'';');
    EXEC(N'UPDATE dbo.PlanesLicencia SET CupoWhatsAppMes = 0 WHERE Codigo = N''Gratuito'';');
END
GO

IF OBJECT_ID(N'dbo.PlanesLicencia', N'U') IS NOT NULL
   AND COL_LENGTH('dbo.PlanesLicencia', 'CupoIAMes') IS NULL
BEGIN
    ALTER TABLE dbo.PlanesLicencia ADD CupoIAMes INT NULL;
    EXEC(N'UPDATE dbo.PlanesLicencia SET CupoIAMes = 30 WHERE Codigo = N''Premium'';');
    EXEC(N'UPDATE dbo.PlanesLicencia SET CupoIAMes = 100 WHERE Codigo = N''AsesorEmpresa'';');
    EXEC(N'UPDATE dbo.PlanesLicencia SET CupoIAMes = 0 WHERE Codigo = N''Gratuito'';');
END
GO

-- Productos: catálogo SENASA (Fase 2, Ola 4).
IF OBJECT_ID(N'dbo.Productos', N'U') IS NOT NULL AND COL_LENGTH('dbo.Productos', 'RegistroSENASA') IS NULL
    ALTER TABLE dbo.Productos ADD RegistroSENASA NVARCHAR(50) NULL;
GO

IF OBJECT_ID(N'dbo.Productos', N'U') IS NOT NULL AND COL_LENGTH('dbo.Productos', 'PrincipioActivo') IS NULL
    ALTER TABLE dbo.Productos ADD PrincipioActivo NVARCHAR(200) NULL;
GO

IF OBJECT_ID(N'dbo.Productos', N'U') IS NOT NULL AND COL_LENGTH('dbo.Productos', 'CarenciaDias') IS NULL
    ALTER TABLE dbo.Productos ADD CarenciaDias INT NULL;
GO

IF OBJECT_ID(N'dbo.Productos', N'U') IS NOT NULL AND COL_LENGTH('dbo.Productos', 'PeriodoReingresoHoras') IS NULL
    ALTER TABLE dbo.Productos ADD PeriodoReingresoHoras INT NULL;
GO

-- ComprasProducto: remito de compra (Fase 2, Ola 4).
IF OBJECT_ID(N'dbo.ComprasProducto', N'U') IS NOT NULL AND COL_LENGTH('dbo.ComprasProducto', 'NumeroRemito') IS NULL
    ALTER TABLE dbo.ComprasProducto ADD NumeroRemito NVARCHAR(100) NULL;
GO

IF OBJECT_ID(N'dbo.ComprasProducto', N'U') IS NOT NULL AND COL_LENGTH('dbo.ComprasProducto', 'FechaRemito') IS NULL
    ALTER TABLE dbo.ComprasProducto ADD FechaRemito DATE NULL;
GO

-- Campos: cliente de la cartera del asesor (Fase 2, Ola 6).
IF OBJECT_ID(N'dbo.Campos', N'U') IS NOT NULL AND COL_LENGTH('dbo.Campos', 'IdClienteAsesor') IS NULL
    ALTER TABLE dbo.Campos ADD IdClienteAsesor INT NULL;
GO

-- MarcasAsesor: white label completo (Fase 2, Ola 6).
IF OBJECT_ID(N'dbo.MarcasAsesor', N'U') IS NOT NULL AND COL_LENGTH('dbo.MarcasAsesor', 'ColorPrimario') IS NULL
    ALTER TABLE dbo.MarcasAsesor ADD ColorPrimario NVARCHAR(7) NULL;
GO

IF OBJECT_ID(N'dbo.MarcasAsesor', N'U') IS NOT NULL AND COL_LENGTH('dbo.MarcasAsesor', 'ColorSecundario') IS NULL
    ALTER TABLE dbo.MarcasAsesor ADD ColorSecundario NVARCHAR(7) NULL;
GO

IF OBJECT_ID(N'dbo.MarcasAsesor', N'U') IS NOT NULL AND COL_LENGTH('dbo.MarcasAsesor', 'TextoPie') IS NULL
    ALTER TABLE dbo.MarcasAsesor ADD TextoPie NVARCHAR(500) NULL;
GO

/* 2. Tablas nuevas de Fase 2 (captura conversacional) */

IF OBJECT_ID(N'dbo.VinculosWhatsApp', N'U') IS NULL
   AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL
   AND OBJECT_ID(N'dbo.Usuarios', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.VinculosWhatsApp (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        IdUsuario INT NOT NULL,
        TelefonoNormalizado NVARCHAR(32) NOT NULL,
        Estado INT NOT NULL,
        CodigoVerificacionHash NVARCHAR(128) NULL,
        CodigoExpira DATETIME2 NULL,
        FechaVerificacion DATETIME2 NULL,
        Activo BIT NOT NULL CONSTRAINT DF_VinculosWhatsApp_Activo DEFAULT 1,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_VinculosWhatsApp_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE,
        CONSTRAINT FK_VinculosWhatsApp_Usuarios FOREIGN KEY (IdUsuario)
            REFERENCES dbo.Usuarios(Id) ON DELETE NO ACTION
    );
END
GO

IF OBJECT_ID(N'dbo.VinculosWhatsApp', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_VinculosWhatsApp_IdLicencia' AND object_id = OBJECT_ID(N'dbo.VinculosWhatsApp'))
    CREATE INDEX IX_VinculosWhatsApp_IdLicencia ON dbo.VinculosWhatsApp(IdLicencia);
GO
IF OBJECT_ID(N'dbo.VinculosWhatsApp', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_VinculosWhatsApp_IdUsuario' AND object_id = OBJECT_ID(N'dbo.VinculosWhatsApp'))
    CREATE INDEX IX_VinculosWhatsApp_IdUsuario ON dbo.VinculosWhatsApp(IdUsuario);
GO
IF OBJECT_ID(N'dbo.VinculosWhatsApp', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_VinculosWhatsApp_IdLicencia_TelefonoNormalizado' AND object_id = OBJECT_ID(N'dbo.VinculosWhatsApp'))
    CREATE UNIQUE INDEX UX_VinculosWhatsApp_IdLicencia_TelefonoNormalizado
        ON dbo.VinculosWhatsApp(IdLicencia, TelefonoNormalizado) WHERE [Activo] = 1;
GO

IF OBJECT_ID(N'dbo.CapturasEntrantes', N'U') IS NULL
   AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL
   AND OBJECT_ID(N'dbo.Usuarios', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.CapturasEntrantes (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        IdUsuario INT NOT NULL,
        Canal INT NOT NULL,
        ProveedorMessageId NVARCHAR(200) NOT NULL,
        TipoMensaje INT NOT NULL,
        Texto NVARCHAR(4000) NULL,
        Transcripcion NVARCHAR(4000) NULL,
        BorradorJson NVARCHAR(MAX) NULL,
        Estado INT NOT NULL,
        IdOperacionResultado INT NULL,
        FechaExpira DATETIME2 NULL,
        Error NVARCHAR(1000) NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_CapturasEntrantes_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE,
        CONSTRAINT FK_CapturasEntrantes_Usuarios FOREIGN KEY (IdUsuario)
            REFERENCES dbo.Usuarios(Id) ON DELETE NO ACTION
    );
END
GO

IF OBJECT_ID(N'dbo.CapturasEntrantes', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_CapturasEntrantes_ProveedorMessageId' AND object_id = OBJECT_ID(N'dbo.CapturasEntrantes'))
    CREATE UNIQUE INDEX UX_CapturasEntrantes_ProveedorMessageId
        ON dbo.CapturasEntrantes(ProveedorMessageId);
GO
IF OBJECT_ID(N'dbo.CapturasEntrantes', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CapturasEntrantes_IdLicencia' AND object_id = OBJECT_ID(N'dbo.CapturasEntrantes'))
    CREATE INDEX IX_CapturasEntrantes_IdLicencia ON dbo.CapturasEntrantes(IdLicencia);
GO
IF OBJECT_ID(N'dbo.CapturasEntrantes', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CapturasEntrantes_IdUsuario' AND object_id = OBJECT_ID(N'dbo.CapturasEntrantes'))
    CREATE INDEX IX_CapturasEntrantes_IdUsuario ON dbo.CapturasEntrantes(IdUsuario);
GO

IF OBJECT_ID(N'dbo.ConsumosServicio', N'U') IS NULL
   AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.ConsumosServicio (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        Servicio NVARCHAR(50) NOT NULL,
        Periodo NVARCHAR(6) NOT NULL,
        Cantidad INT NOT NULL,
        TokensEntrada BIGINT NOT NULL,
        TokensSalida BIGINT NOT NULL,
        CostoEstimadoUsd DECIMAL(18,6) NOT NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_ConsumosServicio_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE
    );
END
GO

IF OBJECT_ID(N'dbo.ConsumosServicio', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ConsumosServicio_IdLicencia' AND object_id = OBJECT_ID(N'dbo.ConsumosServicio'))
    CREATE INDEX IX_ConsumosServicio_IdLicencia ON dbo.ConsumosServicio(IdLicencia);
GO
IF OBJECT_ID(N'dbo.ConsumosServicio', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_ConsumosServicio_IdLicencia_Servicio_Periodo' AND object_id = OBJECT_ID(N'dbo.ConsumosServicio'))
    CREATE UNIQUE INDEX UX_ConsumosServicio_IdLicencia_Servicio_Periodo
        ON dbo.ConsumosServicio(IdLicencia, Servicio, Periodo);
GO

/* 3. Tablas nuevas de Fase 2 (alertas y push) */

IF OBJECT_ID(N'dbo.ReglasAlerta', N'U') IS NULL
   AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.ReglasAlerta (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        IdCampo INT NULL,
        IdLote INT NULL,
        Tipo INT NOT NULL,
        ParametrosJson NVARCHAR(MAX) NULL,
        Canales NVARCHAR(100) NOT NULL,
        IdUsuarioCreador INT NOT NULL,
        Activa BIT NOT NULL CONSTRAINT DF_ReglasAlerta_Activa DEFAULT 1,
        Descripcion NVARCHAR(300) NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_ReglasAlerta_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE
    );
END
GO

IF OBJECT_ID(N'dbo.ReglasAlerta', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ReglasAlerta_IdLicencia' AND object_id = OBJECT_ID(N'dbo.ReglasAlerta'))
    CREATE INDEX IX_ReglasAlerta_IdLicencia ON dbo.ReglasAlerta(IdLicencia);
GO
IF OBJECT_ID(N'dbo.ReglasAlerta', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ReglasAlerta_IdLicencia_Activa' AND object_id = OBJECT_ID(N'dbo.ReglasAlerta'))
    CREATE INDEX IX_ReglasAlerta_IdLicencia_Activa ON dbo.ReglasAlerta(IdLicencia, Activa);
GO

IF OBJECT_ID(N'dbo.PreferenciasAlertaUsuario', N'U') IS NULL
   AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.PreferenciasAlertaUsuario (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        IdUsuario INT NOT NULL,
        Canal NVARCHAR(30) NOT NULL,
        Activo BIT NOT NULL CONSTRAINT DF_PreferenciasAlertaUsuario_Activo DEFAULT 1,
        HoraSilencioDesde INT NULL,
        HoraSilencioHasta INT NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_PreferenciasAlertaUsuario_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE
    );
END
GO

IF OBJECT_ID(N'dbo.PreferenciasAlertaUsuario', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_PreferenciasAlertaUsuario_IdLicencia' AND object_id = OBJECT_ID(N'dbo.PreferenciasAlertaUsuario'))
    CREATE INDEX IX_PreferenciasAlertaUsuario_IdLicencia ON dbo.PreferenciasAlertaUsuario(IdLicencia);
GO
IF OBJECT_ID(N'dbo.PreferenciasAlertaUsuario', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_PreferenciasAlertaUsuario_IdLicencia_IdUsuario_Canal' AND object_id = OBJECT_ID(N'dbo.PreferenciasAlertaUsuario'))
    CREATE UNIQUE INDEX UX_PreferenciasAlertaUsuario_IdLicencia_IdUsuario_Canal
        ON dbo.PreferenciasAlertaUsuario(IdLicencia, IdUsuario, Canal);
GO

IF OBJECT_ID(N'dbo.AlertasEnviadas', N'U') IS NULL
   AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.AlertasEnviadas (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        IdRegla INT NULL,
        Tipo INT NOT NULL,
        ClaveDedupe NVARCHAR(200) NOT NULL,
        Canal NVARCHAR(30) NOT NULL,
        Estado INT NOT NULL,
        Mensaje NVARCHAR(1000) NULL,
        IdNotificacion INT NULL,
        FechaEvento DATETIME2 NULL,
        Error NVARCHAR(1000) NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_AlertasEnviadas_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE
    );
END
GO

IF OBJECT_ID(N'dbo.AlertasEnviadas', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AlertasEnviadas_IdLicencia' AND object_id = OBJECT_ID(N'dbo.AlertasEnviadas'))
    CREATE INDEX IX_AlertasEnviadas_IdLicencia ON dbo.AlertasEnviadas(IdLicencia);
GO
IF OBJECT_ID(N'dbo.AlertasEnviadas', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_AlertasEnviadas_IdLicencia_ClaveDedupe_Canal' AND object_id = OBJECT_ID(N'dbo.AlertasEnviadas'))
    CREATE UNIQUE INDEX UX_AlertasEnviadas_IdLicencia_ClaveDedupe_Canal
        ON dbo.AlertasEnviadas(IdLicencia, ClaveDedupe, Canal);
GO

IF OBJECT_ID(N'dbo.SuscripcionesPush', N'U') IS NULL
   AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.SuscripcionesPush (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        IdUsuario INT NOT NULL,
        Endpoint NVARCHAR(2048) NOT NULL,
        EndpointHash NVARCHAR(64) NOT NULL,
        P256dh NVARCHAR(512) NOT NULL,
        Auth NVARCHAR(256) NOT NULL,
        UserAgent NVARCHAR(300) NULL,
        Activa BIT NOT NULL CONSTRAINT DF_SuscripcionesPush_Activa DEFAULT 1,
        FechaBaja DATETIME2 NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_SuscripcionesPush_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE
    );
END
GO

IF OBJECT_ID(N'dbo.SuscripcionesPush', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SuscripcionesPush_IdLicencia' AND object_id = OBJECT_ID(N'dbo.SuscripcionesPush'))
    CREATE INDEX IX_SuscripcionesPush_IdLicencia ON dbo.SuscripcionesPush(IdLicencia);
GO
IF OBJECT_ID(N'dbo.SuscripcionesPush', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SuscripcionesPush_IdUsuario' AND object_id = OBJECT_ID(N'dbo.SuscripcionesPush'))
    CREATE INDEX IX_SuscripcionesPush_IdUsuario ON dbo.SuscripcionesPush(IdUsuario);
GO
IF OBJECT_ID(N'dbo.SuscripcionesPush', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_SuscripcionesPush_IdLicencia_EndpointHash' AND object_id = OBJECT_ID(N'dbo.SuscripcionesPush'))
    CREATE UNIQUE INDEX UX_SuscripcionesPush_IdLicencia_EndpointHash
        ON dbo.SuscripcionesPush(IdLicencia, EndpointHash);
GO

/* 4. Tablas nuevas de Fase 2 (órdenes de trabajo) */

IF OBJECT_ID(N'dbo.OrdenesTrabajo', N'U') IS NULL
   AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL
   AND OBJECT_ID(N'dbo.Campos', N'U') IS NOT NULL
   AND OBJECT_ID(N'dbo.Campanias', N'U') IS NOT NULL
   AND OBJECT_ID(N'dbo.Lotes', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.OrdenesTrabajo (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        IdCampania INT NOT NULL,
        IdCampo INT NOT NULL,
        IdLote INT NULL,
        TipoLabor INT NOT NULL,
        FechaPlanificada DATE NOT NULL,
        Estado INT NOT NULL,
        Observaciones NVARCHAR(2000) NULL,
        IdUsuarioResponsable INT NOT NULL,
        CondicionesTecnicas NVARCHAR(1000) NULL,
        FechaConfirmacion DATETIME2 NULL,
        ObservacionesConfirmacion NVARCHAR(1000) NULL,
        IdLaborGenerada INT NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_OrdenesTrabajo_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE,
        CONSTRAINT FK_OrdenesTrabajo_Campos FOREIGN KEY (IdCampo)
            REFERENCES dbo.Campos(Id) ON DELETE NO ACTION,
        CONSTRAINT FK_OrdenesTrabajo_Campanias FOREIGN KEY (IdCampania)
            REFERENCES dbo.Campanias(Id) ON DELETE NO ACTION,
        CONSTRAINT FK_OrdenesTrabajo_Lotes FOREIGN KEY (IdLote)
            REFERENCES dbo.Lotes(Id) ON DELETE NO ACTION
    );
END
GO

IF OBJECT_ID(N'dbo.OrdenesTrabajo', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OrdenesTrabajo_IdLicencia' AND object_id = OBJECT_ID(N'dbo.OrdenesTrabajo'))
    CREATE INDEX IX_OrdenesTrabajo_IdLicencia ON dbo.OrdenesTrabajo(IdLicencia);
GO
IF OBJECT_ID(N'dbo.OrdenesTrabajo', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OrdenesTrabajo_IdLicencia_IdCampania' AND object_id = OBJECT_ID(N'dbo.OrdenesTrabajo'))
    CREATE INDEX IX_OrdenesTrabajo_IdLicencia_IdCampania ON dbo.OrdenesTrabajo(IdLicencia, IdCampania);
GO
IF OBJECT_ID(N'dbo.OrdenesTrabajo', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OrdenesTrabajo_IdCampania_Estado' AND object_id = OBJECT_ID(N'dbo.OrdenesTrabajo'))
    CREATE INDEX IX_OrdenesTrabajo_IdCampania_Estado ON dbo.OrdenesTrabajo(IdCampania, Estado);
GO

IF OBJECT_ID(N'dbo.OrdenesTrabajoDetalle', N'U') IS NULL
   AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL
   AND OBJECT_ID(N'dbo.OrdenesTrabajo', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.OrdenesTrabajoDetalle (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        IdOrdenTrabajo INT NOT NULL,
        IdProducto INT NULL,
        ProductoTexto NVARCHAR(200) NULL,
        Dosis DECIMAL(18,4) NULL,
        Unidad NVARCHAR(30) NULL,
        IdDeposito INT NULL,
        Observacion NVARCHAR(500) NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_OrdenesTrabajoDetalle_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE,
        CONSTRAINT FK_OrdenesTrabajoDetalle_OrdenesTrabajo FOREIGN KEY (IdOrdenTrabajo)
            REFERENCES dbo.OrdenesTrabajo(Id) ON DELETE NO ACTION
    );
END
GO

IF OBJECT_ID(N'dbo.OrdenesTrabajoDetalle', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OrdenesTrabajoDetalle_IdLicencia' AND object_id = OBJECT_ID(N'dbo.OrdenesTrabajoDetalle'))
    CREATE INDEX IX_OrdenesTrabajoDetalle_IdLicencia ON dbo.OrdenesTrabajoDetalle(IdLicencia);
GO
IF OBJECT_ID(N'dbo.OrdenesTrabajoDetalle', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OrdenesTrabajoDetalle_IdOrdenTrabajo' AND object_id = OBJECT_ID(N'dbo.OrdenesTrabajoDetalle'))
    CREATE INDEX IX_OrdenesTrabajoDetalle_IdOrdenTrabajo ON dbo.OrdenesTrabajoDetalle(IdOrdenTrabajo);
GO

IF OBJECT_ID(N'dbo.EnlacesOrdenTrabajo', N'U') IS NULL
   AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL
   AND OBJECT_ID(N'dbo.OrdenesTrabajo', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.EnlacesOrdenTrabajo (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        IdOrdenTrabajo INT NOT NULL,
        TokenHash NVARCHAR(128) NOT NULL,
        PermiteConfirmar BIT NOT NULL CONSTRAINT DF_EnlacesOrdenTrabajo_PermiteConfirmar DEFAULT 0,
        FechaExpiracion DATETIME2 NOT NULL,
        Revocado BIT NOT NULL CONSTRAINT DF_EnlacesOrdenTrabajo_Revocado DEFAULT 0,
        UltimoAcceso DATETIME2 NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_EnlacesOrdenTrabajo_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE,
        CONSTRAINT FK_EnlacesOrdenTrabajo_OrdenesTrabajo FOREIGN KEY (IdOrdenTrabajo)
            REFERENCES dbo.OrdenesTrabajo(Id) ON DELETE NO ACTION
    );
END
GO

IF OBJECT_ID(N'dbo.EnlacesOrdenTrabajo', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_EnlacesOrdenTrabajo_TokenHash' AND object_id = OBJECT_ID(N'dbo.EnlacesOrdenTrabajo'))
    CREATE UNIQUE INDEX UX_EnlacesOrdenTrabajo_TokenHash ON dbo.EnlacesOrdenTrabajo(TokenHash);
GO
IF OBJECT_ID(N'dbo.EnlacesOrdenTrabajo', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_EnlacesOrdenTrabajo_IdLicencia' AND object_id = OBJECT_ID(N'dbo.EnlacesOrdenTrabajo'))
    CREATE INDEX IX_EnlacesOrdenTrabajo_IdLicencia ON dbo.EnlacesOrdenTrabajo(IdLicencia);
GO
IF OBJECT_ID(N'dbo.EnlacesOrdenTrabajo', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_EnlacesOrdenTrabajo_IdOrdenTrabajo' AND object_id = OBJECT_ID(N'dbo.EnlacesOrdenTrabajo'))
    CREATE INDEX IX_EnlacesOrdenTrabajo_IdOrdenTrabajo ON dbo.EnlacesOrdenTrabajo(IdOrdenTrabajo);
GO

/* 5. Tablas nuevas de Fase 2 (documentos extraídos) */

IF OBJECT_ID(N'dbo.DocumentosExtraidos', N'U') IS NULL
   AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.DocumentosExtraidos (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        IdUsuario INT NOT NULL,
        NombreArchivo NVARCHAR(300) NOT NULL,
        TipoContenido NVARCHAR(100) NOT NULL,
        TamanoBytes BIGINT NOT NULL,
        TipoDocumento NVARCHAR(50) NOT NULL,
        Estado INT NOT NULL,
        TextoExtraido NVARCHAR(MAX) NULL,
        BorradorJson NVARCHAR(MAX) NULL,
        IdEntidadResultado INT NULL,
        Error NVARCHAR(1000) NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_DocumentosExtraidos_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE
    );
END
GO

IF OBJECT_ID(N'dbo.DocumentosExtraidos', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_DocumentosExtraidos_IdLicencia' AND object_id = OBJECT_ID(N'dbo.DocumentosExtraidos'))
    CREATE INDEX IX_DocumentosExtraidos_IdLicencia ON dbo.DocumentosExtraidos(IdLicencia);
GO

/* 6. Tablas nuevas de Fase 2 (importación de mapas) */

IF OBJECT_ID(N'dbo.ImportacionesMapa', N'U') IS NULL
   AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.ImportacionesMapa (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        IdCampania INT NOT NULL,
        NombreArchivo NVARCHAR(300) NOT NULL,
        Formato NVARCHAR(20) NOT NULL,
        Estado NVARCHAR(30) NOT NULL,
        MensajeError NVARCHAR(1000) NULL,
        IdUsuario INT NOT NULL,
        FilasProcesadas INT NOT NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_ImportacionesMapa_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE
    );
END
GO

IF OBJECT_ID(N'dbo.ImportacionesMapa', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ImportacionesMapa_IdLicencia' AND object_id = OBJECT_ID(N'dbo.ImportacionesMapa'))
    CREATE INDEX IX_ImportacionesMapa_IdLicencia ON dbo.ImportacionesMapa(IdLicencia);
GO
IF OBJECT_ID(N'dbo.ImportacionesMapa', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ImportacionesMapa_IdLicencia_IdCampania' AND object_id = OBJECT_ID(N'dbo.ImportacionesMapa'))
    CREATE INDEX IX_ImportacionesMapa_IdLicencia_IdCampania ON dbo.ImportacionesMapa(IdLicencia, IdCampania);
GO

IF OBJECT_ID(N'dbo.MapasLoteResumen', N'U') IS NULL
   AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL
   AND OBJECT_ID(N'dbo.ImportacionesMapa', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.MapasLoteResumen (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        IdImportacionMapa INT NOT NULL,
        IdLote INT NOT NULL,
        RendimientoPorHa DECIMAL(18,4) NULL,
        Superficie DECIMAL(18,4) NULL,
        Cultivo NVARCHAR(100) NULL,
        Fecha DATE NULL,
        Observacion NVARCHAR(500) NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_MapasLoteResumen_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE,
        CONSTRAINT FK_MapasLoteResumen_ImportacionesMapa FOREIGN KEY (IdImportacionMapa)
            REFERENCES dbo.ImportacionesMapa(Id) ON DELETE NO ACTION
    );
END
GO

IF OBJECT_ID(N'dbo.MapasLoteResumen', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MapasLoteResumen_IdLicencia' AND object_id = OBJECT_ID(N'dbo.MapasLoteResumen'))
    CREATE INDEX IX_MapasLoteResumen_IdLicencia ON dbo.MapasLoteResumen(IdLicencia);
GO
IF OBJECT_ID(N'dbo.MapasLoteResumen', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MapasLoteResumen_IdImportacionMapa' AND object_id = OBJECT_ID(N'dbo.MapasLoteResumen'))
    CREATE INDEX IX_MapasLoteResumen_IdImportacionMapa ON dbo.MapasLoteResumen(IdImportacionMapa);
GO
IF OBJECT_ID(N'dbo.MapasLoteResumen', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MapasLoteResumen_IdLote' AND object_id = OBJECT_ID(N'dbo.MapasLoteResumen'))
    CREATE INDEX IX_MapasLoteResumen_IdLote ON dbo.MapasLoteResumen(IdLote);
GO

/* 7. Tablas nuevas de Fase 2 (cartera de asesores) */

IF OBJECT_ID(N'dbo.ClientesAsesor', N'U') IS NULL
   AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.ClientesAsesor (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        Nombre NVARCHAR(200) NOT NULL,
        CUIT NVARCHAR(20) NULL,
        Contacto NVARCHAR(200) NULL,
        Email NVARCHAR(200) NULL,
        Telefono NVARCHAR(50) NULL,
        Activo BIT NOT NULL CONSTRAINT DF_ClientesAsesor_Activo DEFAULT 1,
        Observacion NVARCHAR(1000) NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_ClientesAsesor_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE
    );
END
GO

IF OBJECT_ID(N'dbo.ClientesAsesor', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ClientesAsesor_IdLicencia' AND object_id = OBJECT_ID(N'dbo.ClientesAsesor'))
    CREATE INDEX IX_ClientesAsesor_IdLicencia ON dbo.ClientesAsesor(IdLicencia);
GO

IF OBJECT_ID(N'dbo.Campos', N'U') IS NOT NULL
   AND OBJECT_ID(N'dbo.ClientesAsesor', N'U') IS NOT NULL
   AND COL_LENGTH('dbo.Campos', 'IdClienteAsesor') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_Campos_ClientesAsesor')
    ALTER TABLE dbo.Campos WITH CHECK ADD CONSTRAINT FK_Campos_ClientesAsesor
        FOREIGN KEY (IdClienteAsesor) REFERENCES dbo.ClientesAsesor(Id) ON DELETE NO ACTION;
GO

IF OBJECT_ID(N'dbo.Campos', N'U') IS NOT NULL
   AND COL_LENGTH('dbo.Campos', 'IdClienteAsesor') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Campos_IdClienteAsesor' AND object_id = OBJECT_ID(N'dbo.Campos'))
    CREATE INDEX IX_Campos_IdClienteAsesor ON dbo.Campos(IdClienteAsesor);
GO

/* 8. Usuario Productor/Lectura acotado a un ClienteAsesor y auditoría de exportaciones */

IF OBJECT_ID(N'dbo.Usuarios', N'U') IS NOT NULL
   AND COL_LENGTH('dbo.Usuarios', 'IdClienteAsesor') IS NULL
    ALTER TABLE dbo.Usuarios ADD IdClienteAsesor INT NULL;
GO

IF OBJECT_ID(N'dbo.Usuarios', N'U') IS NOT NULL
   AND OBJECT_ID(N'dbo.ClientesAsesor', N'U') IS NOT NULL
   AND COL_LENGTH('dbo.Usuarios', 'IdClienteAsesor') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_Usuarios_ClientesAsesor')
    ALTER TABLE dbo.Usuarios WITH CHECK ADD CONSTRAINT FK_Usuarios_ClientesAsesor
        FOREIGN KEY (IdClienteAsesor) REFERENCES dbo.ClientesAsesor(Id) ON DELETE NO ACTION;
GO

IF OBJECT_ID(N'dbo.Usuarios', N'U') IS NOT NULL
   AND COL_LENGTH('dbo.Usuarios', 'IdClienteAsesor') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Usuarios_IdClienteAsesor' AND object_id = OBJECT_ID(N'dbo.Usuarios'))
    CREATE INDEX IX_Usuarios_IdClienteAsesor ON dbo.Usuarios(IdClienteAsesor);
GO

IF OBJECT_ID(N'dbo.AuditoriasExportacion', N'U') IS NULL
   AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.AuditoriasExportacion (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        IdCampania INT NOT NULL,
        IdCampo INT NULL,
        IdLote INT NULL,
        Formato NVARCHAR(10) NOT NULL,
        NombreArchivo NVARCHAR(300) NOT NULL,
        FiltrosJson NVARCHAR(1000) NULL,
        IdUsuario INT NOT NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_AuditoriasExportacion_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE
    );
END
GO

IF OBJECT_ID(N'dbo.AuditoriasExportacion', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AuditoriasExportacion_IdLicencia' AND object_id = OBJECT_ID(N'dbo.AuditoriasExportacion'))
    CREATE INDEX IX_AuditoriasExportacion_IdLicencia ON dbo.AuditoriasExportacion(IdLicencia);
GO
IF OBJECT_ID(N'dbo.AuditoriasExportacion', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AuditoriasExportacion_IdCampania' AND object_id = OBJECT_ID(N'dbo.AuditoriasExportacion'))
    CREATE INDEX IX_AuditoriasExportacion_IdCampania ON dbo.AuditoriasExportacion(IdCampania);
GO
IF OBJECT_ID(N'dbo.AuditoriasExportacion', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AuditoriasExportacion_RegistrationDate' AND object_id = OBJECT_ID(N'dbo.AuditoriasExportacion'))
    CREATE INDEX IX_AuditoriasExportacion_RegistrationDate ON dbo.AuditoriasExportacion(RegistrationDate);
GO

/* 9. Cola persistente del webhook WhatsApp (global, sólo system scope) */

IF OBJECT_ID(N'dbo.MensajesWebhookWhatsApp', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.MensajesWebhookWhatsApp (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        ProveedorMessageId NVARCHAR(200) NOT NULL,
        Telefono NVARCHAR(50) NOT NULL,
        TipoMensaje INT NOT NULL,
        Texto NVARCHAR(4000) NULL,
        MediaId NVARCHAR(300) NULL,
        MimeType NVARCHAR(100) NULL,
        Estado INT NOT NULL CONSTRAINT DF_MensajesWebhookWhatsApp_Estado DEFAULT 1,
        Intentos INT NOT NULL CONSTRAINT DF_MensajesWebhookWhatsApp_Intentos DEFAULT 0,
        ProximoIntento DATETIME2 NULL,
        FechaInicioProcesamiento DATETIME2 NULL,
        FechaFinProcesamiento DATETIME2 NULL,
        Error NVARCHAR(1000) NULL,
        IdCapturaEntrante INT NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL
    );
END
GO

IF OBJECT_ID(N'dbo.MensajesWebhookWhatsApp', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_MensajesWebhookWhatsApp_ProveedorMessageId' AND object_id = OBJECT_ID(N'dbo.MensajesWebhookWhatsApp'))
    CREATE UNIQUE INDEX UX_MensajesWebhookWhatsApp_ProveedorMessageId ON dbo.MensajesWebhookWhatsApp(ProveedorMessageId);
GO
IF OBJECT_ID(N'dbo.MensajesWebhookWhatsApp', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MensajesWebhookWhatsApp_Estado_ProximoIntento' AND object_id = OBJECT_ID(N'dbo.MensajesWebhookWhatsApp'))
    CREATE INDEX IX_MensajesWebhookWhatsApp_Estado_ProximoIntento ON dbo.MensajesWebhookWhatsApp(Estado, ProximoIntento);
GO

/* 10. Fase 2: adjuntos de órdenes de trabajo y marca por cliente de cartera */

IF OBJECT_ID(N'dbo.AdjuntosOrdenTrabajo', N'U') IS NULL
   AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL
   AND OBJECT_ID(N'dbo.OrdenesTrabajo', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.AdjuntosOrdenTrabajo (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        IdOrdenTrabajo INT NOT NULL,
        Tipo NVARCHAR(20) NOT NULL,
        NombreArchivo NVARCHAR(255) NOT NULL,
        ContentType NVARCHAR(100) NOT NULL,
        TamanoBytes INT NOT NULL,
        Contenido VARBINARY(MAX) NOT NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_AdjuntosOrdenTrabajo_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE,
        CONSTRAINT FK_AdjuntosOrdenTrabajo_OrdenesTrabajo FOREIGN KEY (IdOrdenTrabajo)
            REFERENCES dbo.OrdenesTrabajo(Id) ON DELETE NO ACTION
    );
END
GO

IF OBJECT_ID(N'dbo.AdjuntosOrdenTrabajo', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AdjuntosOrdenTrabajo_IdLicencia' AND object_id = OBJECT_ID(N'dbo.AdjuntosOrdenTrabajo'))
    CREATE INDEX IX_AdjuntosOrdenTrabajo_IdLicencia ON dbo.AdjuntosOrdenTrabajo(IdLicencia);
GO
IF OBJECT_ID(N'dbo.AdjuntosOrdenTrabajo', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AdjuntosOrdenTrabajo_IdOrdenTrabajo' AND object_id = OBJECT_ID(N'dbo.AdjuntosOrdenTrabajo'))
    CREATE INDEX IX_AdjuntosOrdenTrabajo_IdOrdenTrabajo ON dbo.AdjuntosOrdenTrabajo(IdOrdenTrabajo);
GO

IF OBJECT_ID(N'dbo.MarcasClienteAsesor', N'U') IS NULL
   AND OBJECT_ID(N'dbo.Licencias', N'U') IS NOT NULL
   AND OBJECT_ID(N'dbo.ClientesAsesor', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.MarcasClienteAsesor (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        IdClienteAsesor INT NOT NULL,
        NombreComercial NVARCHAR(150) NOT NULL,
        EmailContacto NVARCHAR(256) NULL,
        TelefonoContacto NVARCHAR(50) NULL,
        ColorPrimario NVARCHAR(7) NULL,
        ColorSecundario NVARCHAR(7) NULL,
        TextoPie NVARCHAR(500) NULL,
        LogoContenido VARBINARY(MAX) NULL,
        LogoContentType NVARCHAR(50) NULL,
        LogoVersion NVARCHAR(64) NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_MarcasClienteAsesor_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id) ON DELETE CASCADE,
        CONSTRAINT FK_MarcasClienteAsesor_ClientesAsesor FOREIGN KEY (IdClienteAsesor)
            REFERENCES dbo.ClientesAsesor(Id) ON DELETE NO ACTION
    );
END
GO

IF OBJECT_ID(N'dbo.MarcasClienteAsesor', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_MarcasClienteAsesor_IdLicencia_IdClienteAsesor' AND object_id = OBJECT_ID(N'dbo.MarcasClienteAsesor'))
    CREATE UNIQUE INDEX UX_MarcasClienteAsesor_IdLicencia_IdClienteAsesor
        ON dbo.MarcasClienteAsesor(IdLicencia, IdClienteAsesor);
GO
IF OBJECT_ID(N'dbo.MarcasClienteAsesor', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MarcasClienteAsesor_IdClienteAsesor' AND object_id = OBJECT_ID(N'dbo.MarcasClienteAsesor'))
    CREATE INDEX IX_MarcasClienteAsesor_IdClienteAsesor
        ON dbo.MarcasClienteAsesor(IdClienteAsesor);
GO

PRINT 'Migración Fase 2 aplicada. Continuar con fks_compuestas.sql, IX_indices.sql y rls_multitenancy.sql.';
