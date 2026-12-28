
USE master;
GO

ALTER DATABASE AgroForm SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
GO

DROP DATABASE AgroForm;
GO

CREATE DATABASE AgroForm;
GO

USE AgroForm;
GO

CREATE TABLE PlanesLicencia (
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
    PermiteWhatsApp BIT NOT NULL DEFAULT 0,
    CupoWhatsAppMes INT NULL,
    CupoIAMes INT NULL,
    Activo BIT NOT NULL DEFAULT 1,
    Orden INT NOT NULL DEFAULT 0,
    MercadoPagoPreapprovalPlanId NVARCHAR(100) NULL,
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL
);

CREATE UNIQUE INDEX UX_PlanesLicencia_Codigo ON PlanesLicencia(Codigo);

CREATE TABLE Licencias (
    Id INT IDENTITY(1,1) PRIMARY KEY,
    RazonSocial NVARCHAR(200) NOT NULL,
    NombreContacto NVARCHAR(150) NULL,
    NumeroContacto NVARCHAR(50) NULL,
	TipoLicencia INT NOT NULL DEFAULT 0,
    EsPrueba BIT NOT NULL DEFAULT 0,
    FechaFinPrueba DATETIME NULL,
    EsPlanGratuito BIT NOT NULL CONSTRAINT DF_Licencias_EsPlanGratuito DEFAULT(0),
    IdPlan INT NULL,
	Activo BIT NOT NULL DEFAULT 1,
	
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL,
    CONSTRAINT FK_Licencias_PlanesLicencia FOREIGN KEY (IdPlan)
        REFERENCES PlanesLicencia(Id) ON DELETE SET NULL
);

CREATE TABLE PagoLicencias (
    Id INT IDENTITY(1,1) PRIMARY KEY,
    IdLicencia INT NOT NULL,
    TipoPagoLicencia INT NOT NULL DEFAULT 0,
    Precio DECIMAL(18,2) NOT NULL,
    Fecha DATETIME NOT NULL,
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL
    
    CONSTRAINT FK_PagoLicencias_Licencias FOREIGN KEY (IdLicencia) 
        REFERENCES Licencias(Id) ON DELETE CASCADE
);

CREATE TABLE SuscripcionesMercadoPago (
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
        REFERENCES Licencias(Id) ON DELETE CASCADE,
    CONSTRAINT FK_SuscripcionesMercadoPago_PlanesLicencia FOREIGN KEY (IdPlan)
        REFERENCES PlanesLicencia(Id) ON DELETE SET NULL
);

CREATE UNIQUE INDEX UX_SuscripcionesMercadoPago_PreapprovalId ON SuscripcionesMercadoPago(PreapprovalId);
CREATE UNIQUE INDEX UX_SuscripcionesMercadoPago_ExternalReference ON SuscripcionesMercadoPago(ExternalReference);
CREATE INDEX IX_SuscripcionesMercadoPago_IdLicencia ON SuscripcionesMercadoPago(IdLicencia);
CREATE INDEX IX_SuscripcionesMercadoPago_IdLicencia_Estado ON SuscripcionesMercadoPago(IdLicencia, Estado);

CREATE TABLE PagosSuscripcion (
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
        REFERENCES Licencias(Id) ON DELETE CASCADE,
    CONSTRAINT FK_PagosSuscripcion_Suscripciones FOREIGN KEY (IdSuscripcion)
        REFERENCES SuscripcionesMercadoPago(Id) ON DELETE NO ACTION
);

CREATE UNIQUE INDEX UX_PagosSuscripcion_MpPaymentId ON PagosSuscripcion(MpPaymentId);
CREATE INDEX IX_PagosSuscripcion_IdLicencia ON PagosSuscripcion(IdLicencia);
CREATE INDEX IX_PagosSuscripcion_IdSuscripcion ON PagosSuscripcion(IdSuscripcion);

CREATE TABLE EventosWebhookMercadoPago (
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

CREATE UNIQUE INDEX UX_EventosWebhookMercadoPago_EventKey ON EventosWebhookMercadoPago(EventKey);

CREATE TABLE Usuarios (
    Id INT IDENTITY(1,1) PRIMARY KEY,
    IdLicencia INT NULL,
    IdClienteAsesor INT NULL,
    Nombre NVARCHAR(150) NOT NULL,
    Email NVARCHAR(256) NOT NULL,
    Rol INT NOT NULL,
    Activo BIT NOT NULL DEFAULT 1,
    PasswordHash NVARCHAR(MAX) NOT NULL,
    PasswordSalt VARBINARY(MAX) NOT NULL,
    EmailConfirmed BIT DEFAULT 0,
    SuperAdmin BIT DEFAULT 0,
    PhoneNumber NVARCHAR(50) NULL,
	IdMonedaReferencia INT NULL,
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL,
    FOREIGN KEY (IdLicencia) REFERENCES Licencias(Id) ON DELETE CASCADE
);

-- El login resuelve por email, por lo que debe ser único globalmente.
CREATE UNIQUE INDEX IX_Usuarios_Email ON Usuarios(Email);
CREATE INDEX IX_Usuarios_IdLicencia ON Usuarios(IdLicencia);

CREATE TABLE TokensUsuario (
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
        REFERENCES Licencias(Id) ON DELETE NO ACTION,
    CONSTRAINT FK_TokensUsuario_Usuarios FOREIGN KEY (IdUsuario)
        REFERENCES Usuarios(Id) ON DELETE CASCADE
);

CREATE UNIQUE INDEX IX_TokensUsuario_TokenHash ON TokensUsuario(TokenHash);
CREATE INDEX IX_TokensUsuario_IdUsuario ON TokensUsuario(IdUsuario);
CREATE INDEX IX_TokensUsuario_IdLicencia ON TokensUsuario(IdLicencia);

CREATE TABLE Campos (
    Id INT IDENTITY(1,1) PRIMARY KEY,
    IdLicencia INT NOT NULL,
    Nombre NVARCHAR(150) NOT NULL,
    Ubicacion NVARCHAR(250) NULL,
    SuperficieHectareas DECIMAL(10,2) NULL,
    Latitud DECIMAL(18,8) NOT NULL,
    Longitud DECIMAL(18,8) NOT NULL,
	CoordenadasPoligono NVARCHAR(MAX) NULL,
    IdClienteAsesor INT NULL,
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL,
    FOREIGN KEY (IdLicencia) REFERENCES Licencias(Id) ON DELETE CASCADE
);

CREATE TABLE Campanias (
    Id INT IDENTITY(1,1) PRIMARY KEY,
    IdLicencia INT NOT NULL,
    EstadosCampania INT NOT NULL,
    Nombre NVARCHAR(150) NOT NULL,
    FechaInicio DATETIME NOT NULL,
    FechaFin DATETIME NULL,
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL,
    FOREIGN KEY (IdLicencia) REFERENCES Licencias(Id) ON DELETE CASCADE
);

CREATE TABLE Cultivos (
    Id INT IDENTITY(1,1) PRIMARY KEY,
    IdLicencia INT NULL,
    Nombre NVARCHAR(150) NOT NULL,
    Descripcion NVARCHAR(500) NULL,
    Orden INT NULL,
    Activo BIT NOT NULL DEFAULT 1,
    Color NVARCHAR(7) NULL,
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL,
    FOREIGN KEY (IdLicencia) REFERENCES Licencias(Id) ON DELETE CASCADE
);

CREATE TABLE EstadosFenologicos (
    Id INT IDENTITY(1,1) PRIMARY KEY,
    IdLicencia INT NULL,
    IdCultivo INT NOT NULL,
    Codigo NVARCHAR(50) NOT NULL,
    Nombre NVARCHAR(150) NOT NULL,
    Descripcion NVARCHAR(500) NULL,
    Orden INT NULL,
    Activo BIT NOT NULL DEFAULT 1,
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL,
    FOREIGN KEY (IdLicencia) REFERENCES Licencias(Id) ON DELETE NO ACTION,
    FOREIGN KEY (IdCultivo) REFERENCES Cultivos(Id) ON DELETE CASCADE
);

CREATE INDEX IX_EstadosFenologicos_IdLicencia ON EstadosFenologicos(IdLicencia);

-- ============================================
-- TABLA: LicenciasCultivos (Visibility side table)
-- ============================================
CREATE TABLE LicenciasCultivos (
    Id INT IDENTITY(1,1) NOT NULL,
    IdLicencia INT NOT NULL,
    IdCultivo INT NOT NULL,
    Activo BIT NOT NULL DEFAULT 1,
    Orden INT NULL,
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL,
    CONSTRAINT PK_LicenciasCultivos PRIMARY KEY (Id),
    CONSTRAINT UQ_LicenciasCultivos_IdLicencia_IdCultivo UNIQUE (IdLicencia, IdCultivo),
    CONSTRAINT FK_LicenciasCultivos_Licencias
        FOREIGN KEY (IdLicencia) REFERENCES Licencias(Id) ON DELETE CASCADE,
    CONSTRAINT FK_LicenciasCultivos_Cultivos
        FOREIGN KEY (IdCultivo) REFERENCES Cultivos(Id) ON DELETE NO ACTION
);

CREATE TABLE Catalogos (
    Id INT IDENTITY(1,1) PRIMARY KEY,
    Tipo INT NOT NULL, -- Según enum TipoCatalogo
    Nombre NVARCHAR(150) NOT NULL,
    Descripcion NVARCHAR(500) NULL,
    IdLicencia INT NULL,
    Activo BIT NOT NULL DEFAULT 1,
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL,
    FOREIGN KEY (IdLicencia) REFERENCES Licencias(Id) ON DELETE CASCADE
);

-- ============================================
-- TABLA: LicenciasCatalogos (Visibility side table)
-- ============================================
CREATE TABLE LicenciasCatalogos (
    Id INT IDENTITY(1,1) NOT NULL,
    IdLicencia INT NOT NULL,
    IdCatalogo INT NOT NULL,
    Activo BIT NOT NULL DEFAULT 1,
    Orden INT NULL,
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL,
    CONSTRAINT PK_LicenciasCatalogos PRIMARY KEY (Id),
    CONSTRAINT UQ_LicenciasCatalogos_IdLicencia_IdCatalogo UNIQUE (IdLicencia, IdCatalogo),
    CONSTRAINT FK_LicenciasCatalogos_Licencias
        FOREIGN KEY (IdLicencia) REFERENCES Licencias(Id) ON DELETE CASCADE,
    CONSTRAINT FK_LicenciasCatalogos_Catalogos
        FOREIGN KEY (IdCatalogo) REFERENCES Catalogos(Id) ON DELETE NO ACTION
);

CREATE TABLE Lotes (
    Id INT IDENTITY(1,1) PRIMARY KEY,
    IdLicencia INT NOT NULL,
    Nombre NVARCHAR(150) NOT NULL,
    SuperficieHectareas DECIMAL(10,2) NULL,
    IdCampo INT NOT NULL,
    IdCampania INT NOT NULL,
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL,
    FOREIGN KEY (IdCampo) REFERENCES Campos(Id) ON DELETE NO ACTION,
    FOREIGN KEY (IdCampania) REFERENCES Campanias(Id) ON DELETE NO ACTION,
    FOREIGN KEY (IdLicencia) REFERENCES Licencias(Id) ON DELETE CASCADE
);

-- ============================================
-- TABLA: CicloCultivos
-- ============================================
CREATE TABLE CicloCultivos (
    Id INT IDENTITY(1,1) PRIMARY KEY,
    IdLicencia INT NOT NULL,
    IdLote INT NOT NULL,
    IdCultivo INT NOT NULL,
    IdCampania INT NOT NULL,
    Epoca INT NULL,
    FechaInicio DATETIME NULL,
    FechaFin DATETIME NULL,
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL,
    
    FOREIGN KEY (IdLicencia) REFERENCES Licencias(Id) ON DELETE CASCADE,
    FOREIGN KEY (IdLote) REFERENCES Lotes(Id),
    FOREIGN KEY (IdCultivo) REFERENCES Cultivos(Id),
    FOREIGN KEY (IdCampania) REFERENCES Campanias(Id)
);


CREATE TABLE Monedas (
    Id INT IDENTITY(1,1) PRIMARY KEY,
    Codigo NVARCHAR(10) NOT NULL,
    Nombre NVARCHAR(100) NOT NULL,
    Simbolo NVARCHAR(10) NULL,
    TipoCambioReferencia DECIMAL(18,4) NULL,
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL
);

-- UnidadesMedida
CREATE TABLE UnidadesMedida (
    Id INT IDENTITY(1,1) NOT NULL,
    Nombre NVARCHAR(100) NOT NULL,
    Sigla NVARCHAR(20) NOT NULL,
    Categoria INT NOT NULL,
    DimensionBase INT NOT NULL,
    FactorConversion DECIMAL(18,6) NOT NULL DEFAULT 1.0,
    Orden INT NULL,
    Activo BIT NOT NULL DEFAULT 1,
    CONSTRAINT PK_UnidadesMedida PRIMARY KEY CLUSTERED (Id ASC),
    CONSTRAINT CHK_UnidadesMedida_FactorConversion CHECK (FactorConversion > 0)
);

CREATE TABLE Siembras (
    Id INT IDENTITY(1,1) PRIMARY KEY,
    IdCampania INT NOT NULL,
    IdLicencia INT NOT NULL,
    Fecha DATETIME NOT NULL,
    Observacion NVARCHAR(MAX) NULL,
    IdLote INT NOT NULL,
    IdTipoActividad INT NOT NULL,
    IdUsuario INT NULL,
    SuperficieHa DECIMAL(10,2) NULL,
    Superficie DECIMAL(10,2) NULL,
    IdUnidadSuperficie INT NULL,
    DensidadSemillaKgHa DECIMAL(10,2) NULL,
    Densidad DECIMAL(10,2) NULL,
    IdUnidadDensidad INT NULL,
    IdProductoStock INT NULL,
    CantidadProductoStock DECIMAL(18,4) NULL,
    IdDepositoStock INT NULL,
    Costo DECIMAL(18,2) NULL,
	CostoARS DECIMAL(18,2) NULL,
    CostoUSD DECIMAL(18,2) NULL,
    IdCultivo INT NOT NULL,
    IdMetodoSiembra INT NULL,
	IdMoneda INT NOT NULL,
    Epoca INT NULL,
    IdCicloCultivo INT NOT NULL,
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL,
    
    FOREIGN KEY (IdCampania) REFERENCES Campanias(Id),
    FOREIGN KEY (IdLicencia) REFERENCES Licencias(Id) ON DELETE CASCADE,
    FOREIGN KEY (IdLote) REFERENCES Lotes(Id) ON DELETE NO ACTION,
    FOREIGN KEY (IdUsuario) REFERENCES Usuarios(Id),
    FOREIGN KEY (IdCultivo) REFERENCES Cultivos(Id),
    FOREIGN KEY (IdMetodoSiembra) REFERENCES Catalogos(Id),
 FOREIGN KEY (IdMoneda) REFERENCES Monedas(Id) ON DELETE NO ACTION,
    FOREIGN KEY (IdCicloCultivo) REFERENCES CicloCultivos(Id),
    FOREIGN KEY (IdUnidadSuperficie) REFERENCES UnidadesMedida(Id) ON DELETE NO ACTION,
    FOREIGN KEY (IdUnidadDensidad) REFERENCES UnidadesMedida(Id) ON DELETE NO ACTION
);

CREATE TABLE Riegos (
    Id INT IDENTITY(1,1) PRIMARY KEY,
    IdCampania INT NOT NULL,
    IdLicencia INT NOT NULL,
    Fecha DATETIME NOT NULL,
    Observacion NVARCHAR(MAX) NULL,
    IdLote INT NOT NULL,
    IdTipoActividad INT NOT NULL,
    IdUsuario INT NULL,
    HorasRiego DECIMAL(10,2) NULL,
    VolumenAguaM3 DECIMAL(10,2) NULL,
    VolumenAgua DECIMAL(10,2) NULL,
    IdUnidadVolumenAgua INT NULL,
    Costo DECIMAL(18,2) NULL,
	CostoARS DECIMAL(18,2) NULL,
    CostoUSD DECIMAL(18,2) NULL,
    IdMetodoRiego INT NULL,
    IdFuenteAgua INT NULL,
	IdMoneda INT NOT NULL,
    IdCicloCultivo INT NOT NULL,
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL,
    
    FOREIGN KEY (IdCampania) REFERENCES Campanias(Id),
    FOREIGN KEY (IdLicencia) REFERENCES Licencias(Id) ON DELETE CASCADE,
    FOREIGN KEY (IdLote) REFERENCES Lotes(Id) ON DELETE NO ACTION,
    FOREIGN KEY (IdUsuario) REFERENCES Usuarios(Id),
    FOREIGN KEY (IdMetodoRiego) REFERENCES Catalogos(Id),
    FOREIGN KEY (IdFuenteAgua) REFERENCES Catalogos(Id),
 FOREIGN KEY (IdMoneda) REFERENCES Monedas(Id) ON DELETE NO ACTION,
    FOREIGN KEY (IdCicloCultivo) REFERENCES CicloCultivos(Id),
    FOREIGN KEY (IdUnidadVolumenAgua) REFERENCES UnidadesMedida(Id) ON DELETE NO ACTION
);

CREATE TABLE Fertilizaciones (
    Id INT IDENTITY(1,1) PRIMARY KEY,
    IdCampania INT NOT NULL,
    IdLicencia INT NOT NULL,
    Fecha DATETIME NOT NULL,
    Observacion NVARCHAR(MAX) NULL,
    IdLote INT NOT NULL,
    IdTipoActividad INT NOT NULL,
    IdUsuario INT NULL,
    CantidadKgHa DECIMAL(10,2) NULL,
    Cantidad DECIMAL(10,2) NULL,
    IdUnidadCantidad INT NULL,
    IdNutriente INT NULL,
    IdTipoFertilizante INT NULL,
    DosisKgHa DECIMAL(10,2) NULL,
    Dosis DECIMAL(10,2) NULL,
    IdUnidadDosis INT NULL,
    Costo DECIMAL(18,2) NULL,
	CostoARS DECIMAL(18,2) NULL,
    CostoUSD DECIMAL(18,2) NULL,
    IdMetodoAplicacion INT NULL,
	IdMoneda INT NOT NULL,
    IdCicloCultivo INT NOT NULL,
    IdProductoStock INT NULL,
    CantidadProductoStock DECIMAL(18,4) NULL,
    IdDepositoStock INT NULL,
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL,

    FOREIGN KEY (IdCampania) REFERENCES Campanias(Id),
    FOREIGN KEY (IdLicencia) REFERENCES Licencias(Id) ON DELETE CASCADE,
    FOREIGN KEY (IdLote) REFERENCES Lotes(Id) ON DELETE NO ACTION,
    FOREIGN KEY (IdUsuario) REFERENCES Usuarios(Id),
    FOREIGN KEY (IdNutriente) REFERENCES Catalogos(Id),
    FOREIGN KEY (IdTipoFertilizante) REFERENCES Catalogos(Id),
    FOREIGN KEY (IdMetodoAplicacion) REFERENCES Catalogos(Id),
    FOREIGN KEY (IdMoneda) REFERENCES Monedas(Id) ON DELETE NO ACTION,
    FOREIGN KEY (IdCicloCultivo) REFERENCES CicloCultivos(Id),
    FOREIGN KEY (IdUnidadCantidad) REFERENCES UnidadesMedida(Id) ON DELETE NO ACTION,
    FOREIGN KEY (IdUnidadDosis) REFERENCES UnidadesMedida(Id) ON DELETE NO ACTION
);

CREATE TABLE Pulverizaciones (
    Id INT IDENTITY(1,1) PRIMARY KEY,
    IdCampania INT NOT NULL,
    IdLicencia INT NOT NULL,
    Fecha DATETIME NOT NULL,
    Observacion NVARCHAR(MAX) NULL,
    IdLote INT NOT NULL,
    IdTipoActividad INT NOT NULL,
    IdUsuario INT NULL,
    VolumenLitrosHa DECIMAL(10,2) NULL,
    Volumen DECIMAL(10,2) NULL,
    IdUnidadVolumen INT NULL,
    Dosis DECIMAL(10,2) NULL,
    IdUnidadDosis INT NULL,
    CondicionesClimaticas NVARCHAR(200) NULL,
    Costo DECIMAL(18,2) NULL,
	CostoARS DECIMAL(18,2) NULL,
    CostoUSD DECIMAL(18,2) NULL,
    IdProductoAgroquimico INT NULL,
	IdMoneda INT NOT NULL,
    IdCicloCultivo INT NOT NULL,
    IdProductoStock INT NULL,
    CantidadProductoStock DECIMAL(18,4) NULL,
    IdDepositoStock INT NULL,
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL,

    FOREIGN KEY (IdCampania) REFERENCES Campanias(Id),
    FOREIGN KEY (IdLicencia) REFERENCES Licencias(Id) ON DELETE CASCADE,
    FOREIGN KEY (IdLote) REFERENCES Lotes(Id) ON DELETE NO ACTION,
    FOREIGN KEY (IdUsuario) REFERENCES Usuarios(Id),
    FOREIGN KEY (IdProductoAgroquimico) REFERENCES Catalogos(Id),
 FOREIGN KEY (IdMoneda) REFERENCES Monedas(Id) ON DELETE NO ACTION,
    FOREIGN KEY (IdCicloCultivo) REFERENCES CicloCultivos(Id),
    FOREIGN KEY (IdUnidadVolumen) REFERENCES UnidadesMedida(Id) ON DELETE NO ACTION,
    FOREIGN KEY (IdUnidadDosis) REFERENCES UnidadesMedida(Id) ON DELETE NO ACTION
);

CREATE TABLE Monitoreos (
    Id INT IDENTITY(1,1) PRIMARY KEY,
    IdCampania INT NOT NULL,
    IdLicencia INT NOT NULL,
    Fecha DATETIME NOT NULL,
    Observacion NVARCHAR(MAX) NULL,
    Costo DECIMAL(18,2) NULL,
	CostoARS DECIMAL(18,2) NULL,
    CostoUSD DECIMAL(18,2) NULL,
	IdMonitoreo INT NOT NULL,
    IdLote INT NOT NULL,
    IdTipoActividad INT NOT NULL,
    IdUsuario INT NULL,
    IdEstadoFenologico INT NULL,
    IdTipoMonitoreo INT NOT NULL,
	IdMoneda INT NOT NULL,
    IdCicloCultivo INT NOT NULL,
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL,

    FOREIGN KEY (IdCampania) REFERENCES Campanias(Id),
    FOREIGN KEY (IdLicencia) REFERENCES Licencias(Id) ON DELETE CASCADE,
    FOREIGN KEY (IdLote) REFERENCES Lotes(Id) ON DELETE NO ACTION,
    FOREIGN KEY (IdUsuario) REFERENCES Usuarios(Id),
    FOREIGN KEY (IdEstadoFenologico) REFERENCES EstadosFenologicos(Id),
    FOREIGN KEY (IdTipoMonitoreo) REFERENCES Catalogos(Id),
	FOREIGN KEY (IdMoneda) REFERENCES Monedas(Id) ON DELETE NO ACTION,
    FOREIGN KEY (IdCicloCultivo) REFERENCES CicloCultivos(Id)
);

CREATE TABLE AnalisisSuelos (
    Id INT IDENTITY(1,1) PRIMARY KEY,
    IdCampania INT NOT NULL,
    IdLicencia INT NOT NULL,
    Fecha DATETIME NOT NULL,
    Observacion NVARCHAR(MAX) NULL,
    IdLote INT NOT NULL,
    IdTipoActividad INT NOT NULL,
    IdUsuario INT NULL,
    ProfundidadCm DECIMAL(10,2) NULL,
    PH DECIMAL(5,2) NULL,
    MateriaOrganica DECIMAL(10,2) NULL,
    Nitrogeno DECIMAL(10,2) NULL,
    Fosforo DECIMAL(10,2) NULL,
    Potasio DECIMAL(10,2) NULL,
    ConductividadElectrica DECIMAL(10,2) NULL,
    CIC DECIMAL(10,2) NULL,
    Textura NVARCHAR(50) NULL,
    Costo DECIMAL(18,2) NULL,
	CostoARS DECIMAL(18,2) NULL,
    CostoUSD DECIMAL(18,2) NULL,
    IdLaboratorio INT NULL,
	IdMoneda INT NOT NULL,
    IdCicloCultivo INT NOT NULL,
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL,

    FOREIGN KEY (IdCampania) REFERENCES Campanias(Id),
    FOREIGN KEY (IdLicencia) REFERENCES Licencias(Id) ON DELETE CASCADE,
    FOREIGN KEY (IdLote) REFERENCES Lotes(Id) ON DELETE NO ACTION,
    FOREIGN KEY (IdUsuario) REFERENCES Usuarios(Id),
    FOREIGN KEY (IdLaboratorio) REFERENCES Catalogos(Id),
	FOREIGN KEY (IdMoneda) REFERENCES Monedas(Id) ON DELETE NO ACTION,
    FOREIGN KEY (IdCicloCultivo) REFERENCES CicloCultivos(Id)
);

CREATE TABLE Cosechas (
    Id INT IDENTITY(1,1) PRIMARY KEY,
    IdCampania INT NOT NULL,
    IdLicencia INT NOT NULL,
    Fecha DATETIME NOT NULL,
    Observacion NVARCHAR(MAX) NULL,
    IdLote INT NOT NULL,
    IdTipoActividad INT NOT NULL,
    IdUsuario INT NULL,
    RendimientoTonHa DECIMAL(10,2) NULL,
    Rendimiento DECIMAL(10,2) NULL,
    IdUnidadRendimiento INT NULL,
    HumedadGrano DECIMAL(5,2) NULL,
    SuperficieCosechadaHa DECIMAL(10,2) NULL,
    SuperficieCosechada DECIMAL(10,2) NULL,
    IdUnidadSuperficieCosechada INT NULL,
    Costo DECIMAL(18,2) NULL,
	CostoARS DECIMAL(18,2) NULL,
    CostoUSD DECIMAL(18,2) NULL,
    IdCultivo INT NOT NULL,
	IdMoneda INT NOT NULL,
    IdCicloCultivo INT NOT NULL,
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL,

    FOREIGN KEY (IdCampania) REFERENCES Campanias(Id),
    FOREIGN KEY (IdLicencia) REFERENCES Licencias(Id) ON DELETE CASCADE,
    FOREIGN KEY (IdLote) REFERENCES Lotes(Id) ON DELETE NO ACTION,
    FOREIGN KEY (IdUsuario) REFERENCES Usuarios(Id),
    FOREIGN KEY (IdCultivo) REFERENCES Cultivos(Id),
	FOREIGN KEY (IdMoneda) REFERENCES Monedas(Id) ON DELETE NO ACTION,
    FOREIGN KEY (IdCicloCultivo) REFERENCES CicloCultivos(Id)
);

CREATE TABLE OtrasLabores (
    Id INT IDENTITY(1,1) PRIMARY KEY,
    IdCampania INT NOT NULL,
    IdLicencia INT NOT NULL,
    Fecha DATETIME NOT NULL,
    Observacion NVARCHAR(MAX) NULL,
    Costo DECIMAL(18,2) NULL,
	CostoARS DECIMAL(18,2) NULL,
    CostoUSD DECIMAL(18,2) NULL,
    IdLote INT NOT NULL,
    IdTipoActividad INT NOT NULL,
    IdUsuario INT NULL,
	IdMoneda INT NOT NULL,
    IdCicloCultivo INT NOT NULL,
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL,

    FOREIGN KEY (IdCampania) REFERENCES Campanias(Id),
    FOREIGN KEY (IdLicencia) REFERENCES Licencias(Id) ON DELETE CASCADE,
    FOREIGN KEY (IdLote) REFERENCES Lotes(Id) ON DELETE NO ACTION,
    FOREIGN KEY (IdUsuario) REFERENCES Usuarios(Id),
 FOREIGN KEY (IdMoneda) REFERENCES Monedas(Id) ON DELETE NO ACTION,
   FOREIGN KEY (IdCicloCultivo) REFERENCES CicloCultivos(Id)
);

-- ============================================
-- TABLA: Acopios
-- ============================================
CREATE TABLE Acopios (
    Id INT IDENTITY(1,1) PRIMARY KEY,
    IdCampania INT NOT NULL,
    IdLicencia INT NOT NULL,
    Fecha DATETIME NOT NULL,
    Observacion NVARCHAR(MAX) NULL,
    IdLote INT NOT NULL,
    IdTipoActividad INT NOT NULL,
    IdUsuario INT NULL,
    TipoAcopio INT NOT NULL DEFAULT 1,
    Codigo NVARCHAR(50) NOT NULL DEFAULT '',
    FechaIngreso DATETIME2 NULL,
    IdCultivo INT NOT NULL,
    CantidadActualTn DECIMAL(10,2) NULL,
    CapacidadTotalTn DECIMAL(10,2) NULL,
    HumedadGrano DECIMAL(5,2) NULL,
    Estado NVARCHAR(50) NOT NULL DEFAULT '',
    Ubicacion NVARCHAR(150) NOT NULL DEFAULT '',
    -- Silo Bolsa specific
    Longitud DECIMAL(10,2) NULL,
    Diametro DECIMAL(10,2) NULL,
    FechaEmbolsado DATETIME2 NULL,
    -- Silo specific
    TipoSilo NVARCHAR(50) NULL,
    Aireacion BIT NULL,
    TemperaturaGrano DECIMAL(5,2) NULL,
    -- Planta Externa specific
    Empresa NVARCHAR(150) NULL,
    NumeroContrato NVARCHAR(50) NULL,
    TarifaAlmacenaje DECIMAL(18,2) NULL,
    Costo DECIMAL(18,2) NULL,
    CostoARS DECIMAL(18,2) NULL,
    CostoUSD DECIMAL(18,2) NULL,
    IdMoneda INT NOT NULL,
    IdCicloCultivo INT NOT NULL,
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL,

    FOREIGN KEY (IdCampania) REFERENCES Campanias(Id),
    FOREIGN KEY (IdLicencia) REFERENCES Licencias(Id) ON DELETE CASCADE,
    FOREIGN KEY (IdLote) REFERENCES Lotes(Id) ON DELETE NO ACTION,
    FOREIGN KEY (IdUsuario) REFERENCES Usuarios(Id),
    FOREIGN KEY (IdMoneda) REFERENCES Monedas(Id) ON DELETE NO ACTION,
    FOREIGN KEY (IdCicloCultivo) REFERENCES CicloCultivos(Id),
    FOREIGN KEY (IdCultivo) REFERENCES Cultivos(Id)
);

CREATE TABLE RegistrosClima (
    Id INT IDENTITY(1,1) PRIMARY KEY,
    IdLicencia INT NOT NULL,
    IdCampania INT NULL,
    Fecha DATETIME NOT NULL,
    Milimetros DECIMAL(10,2) NOT NULL,
    IdCampo INT NOT NULL,
    TipoClima INT NOT NULL,
    Observaciones NVARCHAR(MAX) NULL,
    Origen TINYINT NOT NULL CONSTRAINT DF_RegistrosClima_Origen DEFAULT 0,
    Fuente NVARCHAR(50) NULL,
    ClaveExterna NVARCHAR(100) NULL,
    Confirmado BIT NOT NULL CONSTRAINT DF_RegistrosClima_Confirmado DEFAULT 0,
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL,
	
    FOREIGN KEY (IdCampania) REFERENCES Campanias(Id),
    FOREIGN KEY (IdCampo) REFERENCES Campos(Id) ON DELETE NO ACTION,
    FOREIGN KEY (IdLicencia) REFERENCES Licencias(Id) ON DELETE CASCADE
);

CREATE TABLE Notificaciones (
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
        REFERENCES Licencias(Id) ON DELETE CASCADE,
    CONSTRAINT FK_Notificaciones_Usuarios FOREIGN KEY (IdUsuario)
        REFERENCES Usuarios(Id) ON DELETE NO ACTION
);


CREATE TABLE TiposActividad (
    Id INT IDENTITY(1,1) PRIMARY KEY,
    Nombre NVARCHAR(100) NOT NULL,
    Icono NVARCHAR(50) NOT NULL,
    ColorIcono NVARCHAR(20),
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL
);

CREATE TABLE [dbo].[ReporteCierreCampania](
    [Id] [int] IDENTITY(1,1) NOT NULL,
    [IdLicencia] [int] NOT NULL,
    [FechaCreacion] [datetime2](7) NOT NULL,
    [FechaModificacion] [datetime2](7) NULL,
    [UsuarioCreacion] [nvarchar](256) NULL,
    [UsuarioModificacion] [nvarchar](256) NULL,
    
    [IdCampania] [int] NOT NULL,
    
    [NombreCampania] [nvarchar](500) NOT NULL,
    [FechaInicio] [datetime2](7) NOT NULL,
    [FechaFin] [datetime2](7) NOT NULL,
    
    [SuperficieTotalHa] [decimal](18,2) NOT NULL,
    [ToneladasProducidas] [decimal](18,2) NOT NULL,
    [CostoPorHaArs] [decimal](18,2) NOT NULL,
    [CostoPorToneladaArs] [decimal](18,2) NOT NULL,
    [CostoPorHaUsd] [decimal](18,2) NOT NULL,
    [CostoPorToneladaUsd] [decimal](18,2) NOT NULL,
    [RendimientoPromedioHa] [decimal](18,2) NOT NULL,
    [MargenBrutoARS] [decimal](18,2) NULL,
    [MargenBrutoUSD] [decimal](18,2) NULL,
    [RentabilidadProyectada] [decimal](18,2) NULL,
    [PrecioConfigurado] [bit] NOT NULL CONSTRAINT [DF_ReporteCierreCampania_PrecioConfigurado] DEFAULT(0),
    [MargenDisponible] [bit] NOT NULL CONSTRAINT [DF_ReporteCierreCampania_MargenDisponible] DEFAULT(0),
    [MensajeMargen] [nvarchar](300) NULL,
    [ToneladasVendidas] [decimal](18,2) NOT NULL CONSTRAINT [DF_ReporteCierreCampania_ToneladasVendidas] DEFAULT(0),
    [CantidadVentas] [int] NOT NULL CONSTRAINT [DF_ReporteCierreCampania_CantidadVentas] DEFAULT(0),
    [IngresoRealARS] [decimal](18,2) NULL,
    [IngresoRealUSD] [decimal](18,2) NULL,
    [MargenRealARS] [decimal](18,2) NULL,
    [MargenRealUSD] [decimal](18,2) NULL,
    [RentabilidadReal] [decimal](18,2) NULL,
    
    [AnalisisSueloArs] [decimal](18,2) NOT NULL,
    [CostoSiembrasArs] [decimal](18,2) NOT NULL,
    [CostoRiegosArs] [decimal](18,2) NOT NULL,
    [CostoPulverizacionesArs] [decimal](18,2) NOT NULL,
    [CostoCosechasArs] [decimal](18,2) NOT NULL,
    [CostoMonitoreosArs] [decimal](18,2) NOT NULL,
    [CostoFertilizantesArs] [decimal](18,2) NOT NULL,
    [CostoOtrasLaboresArs] [decimal](18,2) NOT NULL,
    [CostoAcopiosArs] [decimal](18,2) NOT NULL,
    
    [AnalisisSueloUsd] [decimal](18,2) NOT NULL,
    [CostoSiembrasUsd] [decimal](18,2) NOT NULL,
    [CostoRiegosUsd] [decimal](18,2) NOT NULL,
    [CostoPulverizacionesUsd] [decimal](18,2) NOT NULL,
    [CostoCosechasUsd] [decimal](18,2) NOT NULL,
    [CostoMonitoreosUsd] [decimal](18,2) NOT NULL,
    [CostoFertilizantesUsd] [decimal](18,2) NOT NULL,
    [CostoOtrasLaboresUsd] [decimal](18,2) NOT NULL,
    [CostoAcopiosUsd] [decimal](18,2) NOT NULL,
    
    GastosTotalesArs decimal(18,2) NOT NULL,
	GastosTotalesUsd decimal(18,2) NOT NULL,
	GastosPorCategoriaJson nvarchar(max) NOT NULL,
	 
    [LluviaAcumuladaTotal] [decimal](18,2) NOT NULL,
    [LluviasPorMesJson] [nvarchar](max) NULL,
    [EventosExtremosJson] [nvarchar](max) NULL,
    
    [ResumenPorCultivoJson] [nvarchar](max) NULL,
    [ResumenPorCampoJson] [nvarchar](max) NULL,
    [ResumenPorLoteJson] [nvarchar](max) NULL,
    [ResumenAcopioJson] [nvarchar](max) NULL,
    
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL,
    
    -- Constraints
    CONSTRAINT [PK_ReporteCierreCampania] PRIMARY KEY CLUSTERED ([Id] ASC),
    CONSTRAINT [FK_ReporteCierreCampania_Campania_IdCampania] FOREIGN KEY ([IdCampania])
        REFERENCES [dbo].[Campanias] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_ReporteCierreCampania_Licencia_IdLicencia] FOREIGN KEY ([IdLicencia])
        REFERENCES [dbo].[Licencias] ([Id]) ON DELETE CASCADE
) ON [PRIMARY] TEXTIMAGE_ON [PRIMARY];

-- Un único reporte de cierre (y PDF) por campaña: el modelo ya es uno a uno.
CREATE UNIQUE INDEX UX_ReporteCierreCampania_IdCampania ON [dbo].[ReporteCierreCampania] ([IdCampania]);

CREATE TABLE Gastos (
    Id INT IDENTITY(1,1) PRIMARY KEY,
    TipoGasto INT NOT NULL DEFAULT 0,
    Observacion NVARCHAR(1000) NULL,
    Fecha DATE NOT NULL,
    Costo DECIMAL(18,2) NULL,
    CostoARS DECIMAL(18,2) NULL,
    CostoUSD DECIMAL(18,2) NULL,
    IdMoneda INT NOT NULL,
    IdCampania INT NOT NULL,
    IdLicencia INT NOT NULL,
    
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(100) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(100) NULL,
    
    -- Claves foráneas
    CONSTRAINT FK_Gastos_Monedas FOREIGN KEY (IdMoneda)
        REFERENCES Monedas(Id),
    CONSTRAINT FK_Gastos_Campanias FOREIGN KEY (IdCampania)
        REFERENCES Campanias(Id) ON DELETE NO ACTION,
    CONSTRAINT FK_Gastos_Licencias FOREIGN KEY (IdLicencia)
        REFERENCES Licencias(Id) ON DELETE CASCADE
);

-- ============================================
-- TABLA: OperacionesIdempotentes (claves de sincronización offline por licencia)
-- ============================================
CREATE TABLE OperacionesIdempotentes (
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
        REFERENCES Licencias(Id) ON DELETE CASCADE
);

CREATE UNIQUE INDEX UX_OperacionesIdempotentes_IdLicencia_Tipo_ClaveIdempotencia
    ON OperacionesIdempotentes (IdLicencia, Tipo, ClaveIdempotencia);
CREATE INDEX IX_OperacionesIdempotentes_IdLicencia ON OperacionesIdempotentes (IdLicencia);

-- ============================================
-- TABLA: PreciosGrano (precio de grano por licencia/campania/cultivo)
-- ============================================
CREATE TABLE PreciosGrano (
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
        REFERENCES Licencias(Id) ON DELETE CASCADE,
    CONSTRAINT FK_PreciosGrano_Campanias FOREIGN KEY (IdCampania)
        REFERENCES Campanias(Id) ON DELETE NO ACTION,
    CONSTRAINT FK_PreciosGrano_Cultivos FOREIGN KEY (IdCultivo)
        REFERENCES Cultivos(Id) ON DELETE NO ACTION,
    CONSTRAINT FK_PreciosGrano_Monedas FOREIGN KEY (IdMoneda)
        REFERENCES Monedas(Id) ON DELETE NO ACTION
);

CREATE UNIQUE INDEX UX_PreciosGrano_IdLicencia_IdCampania_IdCultivo
    ON PreciosGrano (IdLicencia, IdCampania, IdCultivo);
CREATE INDEX IX_PreciosGrano_IdLicencia ON PreciosGrano (IdLicencia);
CREATE INDEX IX_PreciosGrano_IdLicencia_IdCampania ON PreciosGrano (IdLicencia, IdCampania);

-- ============================================
-- TABLA: MarcasAsesor (marca blanca del asesor por licencia)
-- ============================================
CREATE TABLE MarcasAsesor (
    Id INT IDENTITY(1,1) PRIMARY KEY,
    IdLicencia INT NOT NULL,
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

    CONSTRAINT FK_MarcasAsesor_Licencias FOREIGN KEY (IdLicencia)
        REFERENCES Licencias(Id) ON DELETE CASCADE
);

CREATE UNIQUE INDEX UX_MarcasAsesor_IdLicencia ON MarcasAsesor (IdLicencia);

-- ============================================
-- TABLA: ReportesCompartidos (links públicos de cierre)
-- ============================================
CREATE TABLE ReportesCompartidos (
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
        REFERENCES Licencias(Id) ON DELETE CASCADE,
    CONSTRAINT FK_ReportesCompartidos_Campanias FOREIGN KEY (IdCampania)
        REFERENCES Campanias(Id) ON DELETE NO ACTION
);

CREATE UNIQUE INDEX UX_ReportesCompartidos_TokenHash ON ReportesCompartidos (TokenHash);
CREATE INDEX IX_ReportesCompartidos_IdLicencia ON ReportesCompartidos (IdLicencia);
CREATE INDEX IX_ReportesCompartidos_IdLicencia_IdCampania ON ReportesCompartidos (IdLicencia, IdCampania);

-- ============================================
-- TABLA: ApiKeysLicencia (API keys por licencia, hash SHA-256)
-- ============================================
CREATE TABLE ApiKeysLicencia (
    Id INT IDENTITY(1,1) PRIMARY KEY,
    IdLicencia INT NOT NULL,
    Nombre NVARCHAR(150) NOT NULL,
    Prefijo NVARCHAR(16) NOT NULL,
    Hash NVARCHAR(64) NOT NULL,
    Activo BIT NOT NULL DEFAULT 1,
    FechaExpiracion DATETIME2 NULL,
    FechaRevocacion DATETIME2 NULL,
    MotivoRevocacion NVARCHAR(300) NULL,
    UltimoUso DATETIME2 NULL,
    CantidadUsos BIGINT NOT NULL DEFAULT 0,
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL,

    CONSTRAINT FK_ApiKeysLicencia_Licencias FOREIGN KEY (IdLicencia)
        REFERENCES Licencias(Id) ON DELETE CASCADE
);

CREATE UNIQUE INDEX UX_ApiKeysLicencia_Prefijo ON ApiKeysLicencia (Prefijo);
CREATE INDEX IX_ApiKeysLicencia_IdLicencia ON ApiKeysLicencia (IdLicencia);

-- ============================================
-- TABLA: AdjuntoOperacion (foto opcional por operación offline, 1 por operación)
-- ============================================
CREATE TABLE AdjuntoOperacion (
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
        REFERENCES Licencias(Id) ON DELETE CASCADE
);

CREATE UNIQUE INDEX UX_AdjuntoOperacion_IdLicencia_TipoEntidad_IdEntidad
    ON AdjuntoOperacion (IdLicencia, TipoEntidad, IdEntidad);
CREATE INDEX IX_AdjuntoOperacion_IdLicencia ON AdjuntoOperacion (IdLicencia);

GO


-- CamposLaborUnidad
CREATE TABLE CamposLaborUnidad (
    Id INT IDENTITY(1,1) NOT NULL,
    IdTipoActividad INT NOT NULL,
    NombreCampo NVARCHAR(100) NOT NULL,
    NombrePropiedad NVARCHAR(100) NOT NULL,
    Etiqueta NVARCHAR(200) NOT NULL DEFAULT '',
    Requerido BIT NOT NULL DEFAULT 0,
    Orden INT NULL,
    Activo BIT NOT NULL DEFAULT 1,
    CONSTRAINT PK_CamposLaborUnidad PRIMARY KEY CLUSTERED (Id ASC),
    CONSTRAINT FK_CamposLaborUnidad_TiposActividad FOREIGN KEY (IdTipoActividad)
        REFERENCES TiposActividad(Id),
    CONSTRAINT UQ_CamposLaborUnidad_IdTipoActividad_NombrePropiedad
        UNIQUE (IdTipoActividad, NombrePropiedad)
);
GO

-- CamposLaborUnidadPermitida
CREATE TABLE CamposLaborUnidadPermitida (
    Id INT IDENTITY(1,1) NOT NULL,
    IdCampoLaborUnidad INT NOT NULL,
    IdUnidadMedida INT NOT NULL,
    EsPredeterminado BIT NOT NULL DEFAULT 0,
    Orden INT NOT NULL DEFAULT 0,
    CONSTRAINT PK_CamposLaborUnidadPermitida PRIMARY KEY CLUSTERED (Id ASC),
    CONSTRAINT FK_CamposLaborUnidadPermitida_CampoLaborUnidad
        FOREIGN KEY (IdCampoLaborUnidad) REFERENCES CamposLaborUnidad(Id),
    CONSTRAINT FK_CamposLaborUnidadPermitida_UnidadesMedida
        FOREIGN KEY (IdUnidadMedida) REFERENCES UnidadesMedida(Id),
    CONSTRAINT UQ_CamposLaborUnidadPermitida_CampoUnidad
        UNIQUE (IdCampoLaborUnidad, IdUnidadMedida)
);
GO

CREATE UNIQUE INDEX IX_CamposLaborUnidadPermitida_Default
    ON CamposLaborUnidadPermitida (IdCampoLaborUnidad, EsPredeterminado)
    WHERE EsPredeterminado = 1;
GO


CREATE TABLE [dbo].[IndicesSatelitales] (
        [Id]              INT            IDENTITY(1,1) NOT NULL,
        [IdLote]          INT            NOT NULL,
        [IdLicencia]      INT            NULL,
        [FechaCaptura]    DATE           NOT NULL,
        [FechaConsulta]   DATETIME2      NOT NULL DEFAULT GETUTCDATE(),
        [Fuente]          VARCHAR(50)    NOT NULL DEFAULT 'Sentinel-2 (Copernicus)',
        [ResolucionMts]   INT            NOT NULL DEFAULT 10,
        [CloudCover]      DECIMAL(5,2)   NULL,
        [NDVI]            DECIMAL(5,3)   NULL,
        [NDWI]            DECIMAL(5,3)   NULL,
        [EVI]             DECIMAL(5,3)   NULL,
        [NDRE]            DECIMAL(5,3)   NULL,
        [SAVI]            DECIMAL(5,3)   NULL,
        [GNDVI]           DECIMAL(5,3)   NULL,
        [EsValido]        BIT            NOT NULL DEFAULT 1,
        [IdCampania]      INT            NULL,

        CONSTRAINT [PK_IndicesSatelitales] PRIMARY KEY CLUSTERED ([Id] ASC),
        CONSTRAINT [FK_IndicesSatelitales_Lotes] FOREIGN KEY ([IdLote])
            REFERENCES [dbo].[Lotes] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_IndicesSatelitales_Licencias] FOREIGN KEY ([IdLicencia])
            REFERENCES [dbo].[Licencias] ([Id]),
        CONSTRAINT [FK_IndicesSatelitales_Campanias] FOREIGN KEY ([IdCampania])
            REFERENCES [dbo].[Campanias] ([Id])
    );
	
GO

CREATE TABLE [dbo].[LotesGeometria] (
        [Id]                       INT            IDENTITY(1,1) NOT NULL,
        [IdLote]                   INT            NOT NULL,
        [IdLicencia]               INT            NULL,
        [GeometriaOriginal]        NVARCHAR(MAX)  NOT NULL,
        [GeometriaSimplificada]    NVARCHAR(MAX)  NOT NULL,
        [ToleranciaSimplificacion] DECIMAL(10,6)  NULL,
        [AreaHa]                   DECIMAL(10,4)  NULL,
        [CentroLat]                DECIMAL(10,7)  NULL,
        [CentroLng]                DECIMAL(10,7)  NULL,
        [BoundsJson]               NVARCHAR(500)  NULL,
        [FechaCalculo]             DATETIME2      NOT NULL DEFAULT GETUTCDATE(),

        CONSTRAINT [PK_LotesGeometria] PRIMARY KEY CLUSTERED ([Id] ASC),
        CONSTRAINT [FK_LotesGeometria_Lotes] FOREIGN KEY ([IdLote])
            REFERENCES [dbo].[Lotes] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_LotesGeometria_Licencias] FOREIGN KEY ([IdLicencia])
            REFERENCES [dbo].[Licencias] ([Id])
    );
	
GO

CREATE TABLE [dbo].[LogsConsultasSatelitales] (
        [Id]              BIGINT         IDENTITY(1,1) NOT NULL,
        [IdLote]          INT            NULL,
        [FechaConsulta]   DATETIME2      NOT NULL DEFAULT GETUTCDATE(),
        [TipoConsulta]    VARCHAR(50)    NOT NULL,
        [IndiceSolicitado] VARCHAR(50)   NOT NULL,
        [FechaDesde]      DATE           NULL,
        [FechaHasta]      DATE           NULL,
        [Parametros]      NVARCHAR(MAX)  NULL,
        [DuracionMs]      INT            NULL,
        [Exitoso]         BIT            NOT NULL DEFAULT 1,
        [ErrorMessage]    NVARCHAR(500)  NULL,
        [CostoEstimado]   DECIMAL(10,8)  NULL,  -- Siempre NULL en Copernicus (sin costo unitario)
        [IdLicencia]      INT            NULL,

        CONSTRAINT [PK_LogsConsultasSatelitales] PRIMARY KEY CLUSTERED ([Id] ASC)
    );
GO

-- ============================================
-- TABLA: EmailEnviado (auditoría global de mails)
-- ============================================
CREATE TABLE EmailEnviado (
    Id BIGINT IDENTITY(1,1) PRIMARY KEY,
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

CREATE INDEX IX_EmailEnviado_Fecha ON EmailEnviado(Fecha);

-- ============================================
-- OLA 2: Depósitos, productos, stock, movimientos y compras
-- ============================================
CREATE TABLE Depositos (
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
        REFERENCES Licencias(Id) ON DELETE CASCADE
);

CREATE INDEX IX_Depositos_IdLicencia ON Depositos(IdLicencia);
CREATE UNIQUE INDEX UX_Depositos_IdLicencia_Predeterminado ON Depositos(IdLicencia) WHERE EsPredeterminado = 1;

CREATE TABLE Productos (
    Id INT IDENTITY(1,1) PRIMARY KEY,
    IdLicencia INT NOT NULL,
    Nombre NVARCHAR(150) NOT NULL,
    Tipo INT NOT NULL CONSTRAINT DF_Productos_Tipo DEFAULT 99,
    IdUnidadMedida INT NULL,
    IdCatalogo INT NULL,
    StockMinimo DECIMAL(18,4) NULL,
    CostoReferencia DECIMAL(18,4) NULL,
    Observacion NVARCHAR(500) NULL,
    RegistroSENASA NVARCHAR(50) NULL,
    PrincipioActivo NVARCHAR(200) NULL,
    CarenciaDias INT NULL,
    PeriodoReingresoHoras INT NULL,
    Activo BIT NOT NULL CONSTRAINT DF_Productos_Activo DEFAULT 1,
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL,
    CONSTRAINT FK_Productos_Licencias FOREIGN KEY (IdLicencia)
        REFERENCES Licencias(Id) ON DELETE CASCADE,
    CONSTRAINT FK_Productos_UnidadesMedida FOREIGN KEY (IdUnidadMedida)
        REFERENCES UnidadesMedida(Id) ON DELETE NO ACTION,
    CONSTRAINT FK_Productos_Catalogos FOREIGN KEY (IdCatalogo)
        REFERENCES Catalogos(Id) ON DELETE NO ACTION
);

CREATE INDEX IX_Productos_IdLicencia ON Productos(IdLicencia);
CREATE INDEX IX_Productos_IdUnidadMedida ON Productos(IdUnidadMedida);
CREATE INDEX IX_Productos_IdCatalogo ON Productos(IdCatalogo);

CREATE TABLE StockProductoDeposito (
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
        REFERENCES Licencias(Id) ON DELETE CASCADE,
    CONSTRAINT FK_StockProductoDeposito_Productos FOREIGN KEY (IdProducto)
        REFERENCES Productos(Id) ON DELETE NO ACTION,
    CONSTRAINT FK_StockProductoDeposito_Depositos FOREIGN KEY (IdDeposito)
        REFERENCES Depositos(Id) ON DELETE NO ACTION
);

CREATE UNIQUE INDEX UX_StockProductoDeposito_IdLicencia_IdProducto_IdDeposito
    ON StockProductoDeposito(IdLicencia, IdProducto, IdDeposito);
CREATE INDEX IX_StockProductoDeposito_IdLicencia ON StockProductoDeposito(IdLicencia);
CREATE INDEX IX_StockProductoDeposito_IdProducto ON StockProductoDeposito(IdProducto);
CREATE INDEX IX_StockProductoDeposito_IdDeposito ON StockProductoDeposito(IdDeposito);

CREATE TABLE MovimientosStock (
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
        REFERENCES Licencias(Id) ON DELETE CASCADE,
    CONSTRAINT FK_MovimientosStock_Productos FOREIGN KEY (IdProducto)
        REFERENCES Productos(Id) ON DELETE NO ACTION,
    CONSTRAINT FK_MovimientosStock_Depositos FOREIGN KEY (IdDeposito)
        REFERENCES Depositos(Id) ON DELETE NO ACTION,
    CONSTRAINT FK_MovimientosStock_Monedas FOREIGN KEY (IdMoneda)
        REFERENCES Monedas(Id) ON DELETE NO ACTION,
    CONSTRAINT FK_MovimientosStock_Campanias FOREIGN KEY (IdCampania)
        REFERENCES Campanias(Id) ON DELETE NO ACTION
);

CREATE INDEX IX_MovimientosStock_IdLicencia ON MovimientosStock(IdLicencia);
CREATE INDEX IX_MovimientosStock_IdLicencia_IdCampania ON MovimientosStock(IdLicencia, IdCampania);
CREATE INDEX IX_MovimientosStock_IdProducto_IdDeposito ON MovimientosStock(IdProducto, IdDeposito);
CREATE INDEX IX_MovimientosStock_IdLabor ON MovimientosStock(IdLabor);

CREATE TABLE ComprasProducto (
    Id INT IDENTITY(1,1) PRIMARY KEY,
    IdLicencia INT NOT NULL,
    Fecha DATE NOT NULL,
    Proveedor NVARCHAR(200) NULL,
    NumeroComprobante NVARCHAR(100) NULL,
    NumeroRemito NVARCHAR(100) NULL,
    FechaRemito DATE NULL,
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
        REFERENCES Licencias(Id) ON DELETE CASCADE,
    CONSTRAINT FK_ComprasProducto_Monedas FOREIGN KEY (IdMoneda)
        REFERENCES Monedas(Id) ON DELETE NO ACTION,
    CONSTRAINT FK_ComprasProducto_Campanias FOREIGN KEY (IdCampania)
        REFERENCES Campanias(Id) ON DELETE NO ACTION,
    CONSTRAINT FK_ComprasProducto_Depositos FOREIGN KEY (IdDeposito)
        REFERENCES Depositos(Id) ON DELETE NO ACTION,
    CONSTRAINT FK_ComprasProducto_Gastos FOREIGN KEY (IdGasto)
        REFERENCES Gastos(Id) ON DELETE NO ACTION
);

CREATE INDEX IX_ComprasProducto_IdLicencia ON ComprasProducto(IdLicencia);
CREATE INDEX IX_ComprasProducto_IdLicencia_IdCampania ON ComprasProducto(IdLicencia, IdCampania);
CREATE INDEX IX_ComprasProducto_IdGasto ON ComprasProducto(IdGasto);

CREATE TABLE CompraProductoDetalle (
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
        REFERENCES Licencias(Id) ON DELETE CASCADE,
    CONSTRAINT FK_CompraProductoDetalle_ComprasProducto FOREIGN KEY (IdCompraProducto)
        REFERENCES ComprasProducto(Id) ON DELETE NO ACTION,
    CONSTRAINT FK_CompraProductoDetalle_Productos FOREIGN KEY (IdProducto)
        REFERENCES Productos(Id) ON DELETE NO ACTION
);

CREATE INDEX IX_CompraProductoDetalle_IdLicencia ON CompraProductoDetalle(IdLicencia);
CREATE INDEX IX_CompraProductoDetalle_IdCompraProducto ON CompraProductoDetalle(IdCompraProducto);
CREATE INDEX IX_CompraProductoDetalle_IdProducto ON CompraProductoDetalle(IdProducto);

ALTER TABLE MovimientosStock WITH CHECK ADD CONSTRAINT FK_MovimientosStock_ComprasProducto
    FOREIGN KEY (IdCompraProducto) REFERENCES ComprasProducto(Id) ON DELETE NO ACTION;
ALTER TABLE MovimientosStock WITH CHECK ADD CONSTRAINT FK_MovimientosStock_CompraProductoDetalle
    FOREIGN KEY (IdCompraProductoDetalle) REFERENCES CompraProductoDetalle(Id) ON DELETE NO ACTION;

-- ============================================
-- OLA 3: Ventas de grano y cotizaciones de mercado (granos.ar)
-- ============================================
CREATE TABLE PreciosMercadoGrano (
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

CREATE UNIQUE INDEX UX_PreciosMercadoGrano_Fecha_Cultivo_Plaza_Fuente
    ON PreciosMercadoGrano(Fecha, Cultivo, Plaza, Fuente);
CREATE INDEX IX_PreciosMercadoGrano_Cultivo_Plaza ON PreciosMercadoGrano(Cultivo, Plaza);

CREATE TABLE VentasGrano (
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
        REFERENCES Licencias(Id) ON DELETE CASCADE,
    CONSTRAINT FK_VentasGrano_Campanias FOREIGN KEY (IdCampania)
        REFERENCES Campanias(Id) ON DELETE NO ACTION,
    CONSTRAINT FK_VentasGrano_Cultivos FOREIGN KEY (IdCultivo)
        REFERENCES Cultivos(Id) ON DELETE NO ACTION,
    CONSTRAINT FK_VentasGrano_Lotes FOREIGN KEY (IdLote)
        REFERENCES Lotes(Id) ON DELETE NO ACTION,
    CONSTRAINT FK_VentasGrano_Monedas FOREIGN KEY (IdMoneda)
        REFERENCES Monedas(Id) ON DELETE NO ACTION
);

CREATE INDEX IX_VentasGrano_IdLicencia ON VentasGrano(IdLicencia);
CREATE INDEX IX_VentasGrano_IdLicencia_IdCampania ON VentasGrano(IdLicencia, IdCampania);
CREATE INDEX IX_VentasGrano_IdCultivo ON VentasGrano(IdCultivo);
CREATE INDEX IX_VentasGrano_IdLote ON VentasGrano(IdLote);

-- ============================================
-- OLA 4: Portal público de solo lectura y consola SuperAdmin
-- ============================================
CREATE TABLE EnlacesPortalPublico (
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
        REFERENCES Licencias(Id) ON DELETE CASCADE,
    CONSTRAINT FK_EnlacesPortalPublico_Campanias FOREIGN KEY (IdCampania)
        REFERENCES Campanias(Id) ON DELETE NO ACTION,
    CONSTRAINT FK_EnlacesPortalPublico_Campos FOREIGN KEY (IdCampo)
        REFERENCES Campos(Id) ON DELETE NO ACTION
);

CREATE UNIQUE INDEX UX_EnlacesPortalPublico_TokenHash ON EnlacesPortalPublico(TokenHash);
CREATE INDEX IX_EnlacesPortalPublico_IdLicencia ON EnlacesPortalPublico(IdLicencia);
CREATE INDEX IX_EnlacesPortalPublico_IdLicencia_IdCampania ON EnlacesPortalPublico(IdLicencia, IdCampania);

CREATE TABLE NotasLicencia (
    Id INT IDENTITY(1,1) PRIMARY KEY,
    IdLicencia INT NOT NULL,
    Contenido NVARCHAR(2000) NOT NULL,
    Importante BIT NOT NULL CONSTRAINT DF_NotasLicencia_Importante DEFAULT 0,
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL,
    CONSTRAINT FK_NotasLicencia_Licencias FOREIGN KEY (IdLicencia)
        REFERENCES Licencias(Id) ON DELETE CASCADE
);

CREATE INDEX IX_NotasLicencia_IdLicencia ON NotasLicencia(IdLicencia);

CREATE TABLE AuditoriaAdmin (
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

CREATE INDEX IX_AuditoriaAdmin_IdLicenciaAfectada ON AuditoriaAdmin(IdLicenciaAfectada);
CREATE INDEX IX_AuditoriaAdmin_Fecha ON AuditoriaAdmin(Fecha);

-- ============================================
-- FASE 2: captura conversacional, alertas/push, órdenes de trabajo,
-- documentos extraídos, importación de mapas y cartera de asesores
-- ============================================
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

CREATE INDEX IX_VinculosWhatsApp_IdLicencia ON dbo.VinculosWhatsApp(IdLicencia);
CREATE INDEX IX_VinculosWhatsApp_IdUsuario ON dbo.VinculosWhatsApp(IdUsuario);
CREATE UNIQUE INDEX UX_VinculosWhatsApp_IdLicencia_TelefonoNormalizado
    ON dbo.VinculosWhatsApp(IdLicencia, TelefonoNormalizado) WHERE [Activo] = 1;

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

CREATE UNIQUE INDEX UX_CapturasEntrantes_ProveedorMessageId
    ON dbo.CapturasEntrantes(ProveedorMessageId);
CREATE INDEX IX_CapturasEntrantes_IdLicencia ON dbo.CapturasEntrantes(IdLicencia);
CREATE INDEX IX_CapturasEntrantes_IdUsuario ON dbo.CapturasEntrantes(IdUsuario);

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

CREATE INDEX IX_ConsumosServicio_IdLicencia ON dbo.ConsumosServicio(IdLicencia);
CREATE UNIQUE INDEX UX_ConsumosServicio_IdLicencia_Servicio_Periodo
    ON dbo.ConsumosServicio(IdLicencia, Servicio, Periodo);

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

CREATE INDEX IX_ReglasAlerta_IdLicencia ON dbo.ReglasAlerta(IdLicencia);
CREATE INDEX IX_ReglasAlerta_IdLicencia_Activa ON dbo.ReglasAlerta(IdLicencia, Activa);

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

CREATE INDEX IX_PreferenciasAlertaUsuario_IdLicencia ON dbo.PreferenciasAlertaUsuario(IdLicencia);
CREATE UNIQUE INDEX UX_PreferenciasAlertaUsuario_IdLicencia_IdUsuario_Canal
    ON dbo.PreferenciasAlertaUsuario(IdLicencia, IdUsuario, Canal);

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

CREATE INDEX IX_AlertasEnviadas_IdLicencia ON dbo.AlertasEnviadas(IdLicencia);
CREATE UNIQUE INDEX UX_AlertasEnviadas_IdLicencia_ClaveDedupe_Canal
    ON dbo.AlertasEnviadas(IdLicencia, ClaveDedupe, Canal);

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

CREATE INDEX IX_SuscripcionesPush_IdLicencia ON dbo.SuscripcionesPush(IdLicencia);
CREATE INDEX IX_SuscripcionesPush_IdUsuario ON dbo.SuscripcionesPush(IdUsuario);
CREATE UNIQUE INDEX UX_SuscripcionesPush_IdLicencia_EndpointHash
    ON dbo.SuscripcionesPush(IdLicencia, EndpointHash);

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

CREATE INDEX IX_OrdenesTrabajo_IdLicencia ON dbo.OrdenesTrabajo(IdLicencia);
CREATE INDEX IX_OrdenesTrabajo_IdLicencia_IdCampania ON dbo.OrdenesTrabajo(IdLicencia, IdCampania);
CREATE INDEX IX_OrdenesTrabajo_IdCampania_Estado ON dbo.OrdenesTrabajo(IdCampania, Estado);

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

CREATE INDEX IX_OrdenesTrabajoDetalle_IdLicencia ON dbo.OrdenesTrabajoDetalle(IdLicencia);
CREATE INDEX IX_OrdenesTrabajoDetalle_IdOrdenTrabajo ON dbo.OrdenesTrabajoDetalle(IdOrdenTrabajo);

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

CREATE UNIQUE INDEX UX_EnlacesOrdenTrabajo_TokenHash ON dbo.EnlacesOrdenTrabajo(TokenHash);
CREATE INDEX IX_EnlacesOrdenTrabajo_IdLicencia ON dbo.EnlacesOrdenTrabajo(IdLicencia);
CREATE INDEX IX_EnlacesOrdenTrabajo_IdOrdenTrabajo ON dbo.EnlacesOrdenTrabajo(IdOrdenTrabajo);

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

CREATE INDEX IX_AdjuntosOrdenTrabajo_IdLicencia ON dbo.AdjuntosOrdenTrabajo(IdLicencia);
CREATE INDEX IX_AdjuntosOrdenTrabajo_IdOrdenTrabajo ON dbo.AdjuntosOrdenTrabajo(IdOrdenTrabajo);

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

CREATE INDEX IX_DocumentosExtraidos_IdLicencia ON dbo.DocumentosExtraidos(IdLicencia);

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

CREATE INDEX IX_ImportacionesMapa_IdLicencia ON dbo.ImportacionesMapa(IdLicencia);
CREATE INDEX IX_ImportacionesMapa_IdLicencia_IdCampania ON dbo.ImportacionesMapa(IdLicencia, IdCampania);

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

CREATE INDEX IX_MapasLoteResumen_IdLicencia ON dbo.MapasLoteResumen(IdLicencia);
CREATE INDEX IX_MapasLoteResumen_IdImportacionMapa ON dbo.MapasLoteResumen(IdImportacionMapa);
CREATE INDEX IX_MapasLoteResumen_IdLote ON dbo.MapasLoteResumen(IdLote);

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

CREATE INDEX IX_ClientesAsesor_IdLicencia ON dbo.ClientesAsesor(IdLicencia);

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

CREATE UNIQUE INDEX UX_MarcasClienteAsesor_IdLicencia_IdClienteAsesor
    ON dbo.MarcasClienteAsesor(IdLicencia, IdClienteAsesor);
CREATE INDEX IX_MarcasClienteAsesor_IdClienteAsesor
    ON dbo.MarcasClienteAsesor(IdClienteAsesor);

ALTER TABLE dbo.Campos WITH CHECK ADD CONSTRAINT FK_Campos_ClientesAsesor
    FOREIGN KEY (IdClienteAsesor) REFERENCES dbo.ClientesAsesor(Id) ON DELETE NO ACTION;
CREATE INDEX IX_Campos_IdClienteAsesor ON dbo.Campos(IdClienteAsesor);

ALTER TABLE dbo.Usuarios WITH CHECK ADD CONSTRAINT FK_Usuarios_ClientesAsesor
    FOREIGN KEY (IdClienteAsesor) REFERENCES dbo.ClientesAsesor(Id) ON DELETE NO ACTION;
CREATE INDEX IX_Usuarios_IdClienteAsesor ON dbo.Usuarios(IdClienteAsesor);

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

CREATE INDEX IX_AuditoriasExportacion_IdLicencia ON dbo.AuditoriasExportacion(IdLicencia);
CREATE INDEX IX_AuditoriasExportacion_IdCampania ON dbo.AuditoriasExportacion(IdCampania);
CREATE INDEX IX_AuditoriasExportacion_RegistrationDate ON dbo.AuditoriasExportacion(RegistrationDate);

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

CREATE UNIQUE INDEX UX_MensajesWebhookWhatsApp_ProveedorMessageId
    ON dbo.MensajesWebhookWhatsApp(ProveedorMessageId);
CREATE INDEX IX_MensajesWebhookWhatsApp_Estado_ProximoIntento
    ON dbo.MensajesWebhookWhatsApp(Estado, ProximoIntento);

-- ============================================
-- Seed de planes comerciales (configurables desde SuperAdmin)
-- ============================================
IF NOT EXISTS (SELECT 1 FROM PlanesLicencia WHERE Codigo = N'Gratuito')
    INSERT INTO PlanesLicencia (Codigo, Nombre, Descripcion, PrecioMensual, PeriodicidadMeses, DiasPrueba,
        MaxCampos, MaxHectareas, MaxLotes, MaxUsuarios, MaxCampanias, MaxPdfPorCampania, PermiteMarcaAsesor, PermiteSatelite, PermiteIA, PermiteWhatsApp, CupoWhatsAppMes, CupoIAMes, Activo, Orden)
    VALUES (N'Gratuito', N'Gratuito', N'Plan gratuito Campo Único: 1 campo, hasta 200 ha, 10 lotes, 1 usuario y 1 campaña.',
        0, 1, 0, 1, 200, 10, 1, 1, 1, 0, 0, 0, 0, 0, 0, 1, 1);

IF NOT EXISTS (SELECT 1 FROM PlanesLicencia WHERE Codigo = N'Premium')
    INSERT INTO PlanesLicencia (Codigo, Nombre, Descripcion, PrecioMensual, PeriodicidadMeses, DiasPrueba,
        MaxCampos, MaxHectareas, MaxLotes, MaxUsuarios, MaxCampanias, MaxPdfPorCampania, PermiteMarcaAsesor, PermiteSatelite, PermiteIA, PermiteWhatsApp, CupoWhatsAppMes, CupoIAMes, Activo, Orden)
    VALUES (N'Premium', N'Premium', N'Plan Premium para productores: sin límites del plan gratuito y marca del asesor.',
        29900, 1, 30, NULL, NULL, NULL, NULL, NULL, NULL, 1, 1, 1, 1, 30, 30, 1, 2);

IF NOT EXISTS (SELECT 1 FROM PlanesLicencia WHERE Codigo = N'AsesorEmpresa')
    INSERT INTO PlanesLicencia (Codigo, Nombre, Descripcion, PrecioMensual, PeriodicidadMeses, DiasPrueba,
        MaxCampos, MaxHectareas, MaxLotes, MaxUsuarios, MaxCampanias, MaxPdfPorCampania, PermiteMarcaAsesor, PermiteSatelite, PermiteIA, PermiteWhatsApp, CupoWhatsAppMes, CupoIAMes, Activo, Orden)
    VALUES (N'AsesorEmpresa', N'Asesor/Empresa', N'Plan Asesor/Empresa para agronomías, asesores y equipos.',
        59900, 1, 30, NULL, NULL, NULL, NULL, NULL, NULL, 1, 1, 1, 1, 100, 100, 1, 3);
GO

