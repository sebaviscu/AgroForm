USE AgroForm;
GO
-- ============================================
-- ÍNDICES MULTITENANT (IdLicencia) - Prioridad CRÍTICA
-- ============================================

-- Tablas principales con IdLicencia
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Campos_IdLicencia')
CREATE  INDEX [IX_Campos_IdLicencia] ON Campos (IdLicencia);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Campanias_IdLicencia')
CREATE  INDEX [IX_Campanias_IdLicencia] ON Campanias (IdLicencia);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Lotes_IdLicencia')
CREATE  INDEX [IX_Lotes_IdLicencia] ON Lotes (IdLicencia);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CicloCultivos_IdLicencia')
CREATE  INDEX [IX_CicloCultivos_IdLicencia] ON CicloCultivos (IdLicencia);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_RegistrosClima_IdLicencia')
CREATE  INDEX [IX_RegistrosClima_IdLicencia] ON RegistrosClima (IdLicencia);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Gastos_IdLicencia')
CREATE  INDEX [IX_Gastos_IdLicencia] ON Gastos (IdLicencia);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ReporteCierreCampania_IdLicencia')
CREATE  INDEX [IX_ReporteCierreCampania_IdLicencia] ON ReporteCierreCampania (IdLicencia);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Usuarios_IdLicencia')
CREATE  INDEX [IX_Usuarios_IdLicencia] ON Usuarios (IdLicencia);
GO

-- Tablas de actividades (todas usan IdLicencia)
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Siembras_IdLicencia')
CREATE  INDEX [IX_Siembras_IdLicencia] ON Siembras (IdLicencia);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Riegos_IdLicencia')
CREATE  INDEX [IX_Riegos_IdLicencia] ON Riegos (IdLicencia);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Fertilizaciones_IdLicencia')
CREATE  INDEX [IX_Fertilizaciones_IdLicencia] ON Fertilizaciones (IdLicencia);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Pulverizaciones_IdLicencia')
CREATE  INDEX [IX_Pulverizaciones_IdLicencia] ON Pulverizaciones (IdLicencia);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Monitoreos_IdLicencia')
CREATE  INDEX [IX_Monitoreos_IdLicencia] ON Monitoreos (IdLicencia);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AnalisisSuelos_IdLicencia')
CREATE  INDEX [IX_AnalisisSuelos_IdLicencia] ON AnalisisSuelos (IdLicencia);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Cosechas_IdLicencia')
CREATE  INDEX [IX_Cosechas_IdLicencia] ON Cosechas (IdLicencia);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OtrasLabores_IdLicencia')
CREATE  INDEX [IX_OtrasLabores_IdLicencia] ON OtrasLabores (IdLicencia);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Acopios_IdLicencia')
CREATE  INDEX [IX_Acopios_IdLicencia] ON Acopios (IdLicencia);
GO

-- ============================================
-- ÍNDICES COMPUESTOS (IdLicencia + IdCampania) - Prioridad CRÍTICA
-- ============================================
-- Para el SP GetLaboresByAsync y consultas frecuentes
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Siembras_IdLicencia_IdCampania')
CREATE  INDEX [IX_Siembras_IdLicencia_IdCampania] ON Siembras (IdLicencia, IdCampania);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Riegos_IdLicencia_IdCampania')
CREATE  INDEX [IX_Riegos_IdLicencia_IdCampania] ON Riegos (IdLicencia, IdCampania);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Fertilizaciones_IdLicencia_IdCampania')
CREATE  INDEX [IX_Fertilizaciones_IdLicencia_IdCampania] ON Fertilizaciones (IdLicencia, IdCampania);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Pulverizaciones_IdLicencia_IdCampania')
CREATE  INDEX [IX_Pulverizaciones_IdLicencia_IdCampania] ON Pulverizaciones (IdLicencia, IdCampania);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Monitoreos_IdLicencia_IdCampania')
CREATE  INDEX [IX_Monitoreos_IdLicencia_IdCampania] ON Monitoreos (IdLicencia, IdCampania);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AnalisisSuelos_IdLicencia_IdCampania')
CREATE  INDEX [IX_AnalisisSuelos_IdLicencia_IdCampania] ON AnalisisSuelos (IdLicencia, IdCampania);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Cosechas_IdLicencia_IdCampania')
CREATE  INDEX [IX_Cosechas_IdLicencia_IdCampania] ON Cosechas (IdLicencia, IdCampania);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OtrasLabores_IdLicencia_IdCampania')
CREATE  INDEX [IX_OtrasLabores_IdLicencia_IdCampania] ON OtrasLabores (IdLicencia, IdCampania);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Acopios_IdLicencia_IdCampania')
CREATE  INDEX [IX_Acopios_IdLicencia_IdCampania] ON Acopios (IdLicencia, IdCampania);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Lotes_IdLicencia_IdCampania')
CREATE  INDEX [IX_Lotes_IdLicencia_IdCampania] ON Lotes (IdLicencia, IdCampania);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CicloCultivos_IdLicencia_IdCampania')
CREATE  INDEX [IX_CicloCultivos_IdLicencia_IdCampania] ON CicloCultivos (IdLicencia, IdCampania);
GO

-- ============================================
-- ÍNDICES POR LOTE (IdLicencia + IdLote) - Prioridad ALTA
-- ============================================
-- Para búsquedas por lote (muy frecuente en actividades)
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Siembras_IdLicencia_IdLote')
CREATE  INDEX [IX_Siembras_IdLicencia_IdLote] ON Siembras (IdLicencia, IdLote);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Riegos_IdLicencia_IdLote')
CREATE  INDEX [IX_Riegos_IdLicencia_IdLote] ON Riegos (IdLicencia, IdLote);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Fertilizaciones_IdLicencia_IdLote')
CREATE  INDEX [IX_Fertilizaciones_IdLicencia_IdLote] ON Fertilizaciones (IdLicencia, IdLote);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Pulverizaciones_IdLicencia_IdLote')
CREATE  INDEX [IX_Pulverizaciones_IdLicencia_IdLote] ON Pulverizaciones (IdLicencia, IdLote);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Monitoreos_IdLicencia_IdLote')
CREATE  INDEX [IX_Monitoreos_IdLicencia_IdLote] ON Monitoreos (IdLicencia, IdLote);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AnalisisSuelos_IdLicencia_IdLote')
CREATE  INDEX [IX_AnalisisSuelos_IdLicencia_IdLote] ON AnalisisSuelos (IdLicencia, IdLote);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Cosechas_IdLicencia_IdLote')
CREATE  INDEX [IX_Cosechas_IdLicencia_IdLote] ON Cosechas (IdLicencia, IdLote);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OtrasLabores_IdLicencia_IdLote')
CREATE  INDEX [IX_OtrasLabores_IdLicencia_IdLote] ON OtrasLabores (IdLicencia, IdLote);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Acopios_IdLicencia_IdLote')
CREATE  INDEX [IX_Acopios_IdLicencia_IdLote] ON Acopios (IdLicencia, IdLote);
GO

-- ============================================
-- ÍNDICES PARA JOINS FRECUENTES - Prioridad IMPORTANTE
-- ============================================
-- Para joins con Lotes
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Lotes_IdCampo')
CREATE  INDEX [IX_Lotes_IdCampo] ON Lotes (IdCampo);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CicloCultivos_IdLote')
CREATE  INDEX [IX_CicloCultivos_IdLote] ON CicloCultivos (IdLote);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CicloCultivos_IdCultivo')
CREATE  INDEX [IX_CicloCultivos_IdCultivo] ON CicloCultivos (IdCultivo);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CicloCultivos_IdCampania')
CREATE  INDEX [IX_CicloCultivos_IdCampania] ON CicloCultivos (IdCampania);
GO

-- ============================================
-- ÍNDICES PARA TABLAS DE VISIBILIDAD
-- ============================================
-- Cultivo
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Cultivos_IdLicencia')
CREATE  INDEX [IX_Cultivos_IdLicencia] ON Cultivos (IdLicencia);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_LicenciasCultivos_IdLicencia')
CREATE  INDEX [IX_LicenciasCultivos_IdLicencia] ON LicenciasCultivos (IdLicencia);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_LicenciasCultivos_IdCultivo')
CREATE  INDEX [IX_LicenciasCultivos_IdCultivo] ON LicenciasCultivos (IdCultivo);
GO

-- Catalogo
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Catalogos_IdLicencia')
CREATE  INDEX [IX_Catalogos_IdLicencia] ON Catalogos (IdLicencia);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_LicenciasCatalogos_IdLicencia')
CREATE  INDEX [IX_LicenciasCatalogos_IdLicencia] ON LicenciasCatalogos (IdLicencia);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_LicenciasCatalogos_IdCatalogo')
CREATE  INDEX [IX_LicenciasCatalogos_IdCatalogo] ON LicenciasCatalogos (IdCatalogo);
GO

-- ============================================
-- ÍNDICES ADICIONALES IMPORTANTES
-- ============================================
-- Para búsquedas por fecha en actividades
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Siembras_IdLicencia_Fecha')
CREATE  INDEX [IX_Siembras_IdLicencia_Fecha] ON Siembras (IdLicencia, Fecha);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Riegos_IdLicencia_Fecha')
CREATE  INDEX [IX_Riegos_IdLicencia_Fecha] ON Riegos (IdLicencia, Fecha);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Fertilizaciones_IdLicencia_Fecha')
CREATE  INDEX [IX_Fertilizaciones_IdLicencia_Fecha] ON Fertilizaciones (IdLicencia, Fecha);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Pulverizaciones_IdLicencia_Fecha')
CREATE  INDEX [IX_Pulverizaciones_IdLicencia_Fecha] ON Pulverizaciones (IdLicencia, Fecha);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Monitoreos_IdLicencia_Fecha')
CREATE  INDEX [IX_Monitoreos_IdLicencia_Fecha] ON Monitoreos (IdLicencia, Fecha);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AnalisisSuelos_IdLicencia_Fecha')
CREATE  INDEX [IX_AnalisisSuelos_IdLicencia_Fecha] ON AnalisisSuelos (IdLicencia, Fecha);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Cosechas_IdLicencia_Fecha')
CREATE  INDEX [IX_Cosechas_IdLicencia_Fecha] ON Cosechas (IdLicencia, Fecha);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OtrasLabores_IdLicencia_Fecha')
CREATE  INDEX [IX_OtrasLabores_IdLicencia_Fecha] ON OtrasLabores (IdLicencia, Fecha);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Acopios_IdLicencia_Fecha')
CREATE  INDEX [IX_Acopios_IdLicencia_Fecha] ON Acopios (IdLicencia, Fecha);
GO

-- ============================================
-- ÍNDICES: FK de Unidades de Medida en tablas de labor
-- ============================================
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Siembras_IdUnidadSuperficie')
CREATE  INDEX [IX_Siembras_IdUnidadSuperficie] ON Siembras (IdUnidadSuperficie);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Siembras_IdUnidadDensidad')
CREATE  INDEX [IX_Siembras_IdUnidadDensidad] ON Siembras (IdUnidadDensidad);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Pulverizaciones_IdUnidadVolumen')
CREATE  INDEX [IX_Pulverizaciones_IdUnidadVolumen] ON Pulverizaciones (IdUnidadVolumen);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Pulverizaciones_IdUnidadDosis')
CREATE  INDEX [IX_Pulverizaciones_IdUnidadDosis] ON Pulverizaciones (IdUnidadDosis);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Fertilizaciones_IdUnidadCantidad')
CREATE  INDEX [IX_Fertilizaciones_IdUnidadCantidad] ON Fertilizaciones (IdUnidadCantidad);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Fertilizaciones_IdUnidadDosis')
CREATE  INDEX [IX_Fertilizaciones_IdUnidadDosis] ON Fertilizaciones (IdUnidadDosis);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Riegos_IdUnidadVolumenAgua')
CREATE  INDEX [IX_Riegos_IdUnidadVolumenAgua] ON Riegos (IdUnidadVolumenAgua);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Cosechas_IdUnidadRendimiento')
CREATE  INDEX [IX_Cosechas_IdUnidadRendimiento] ON Cosechas (IdUnidadRendimiento);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Cosechas_IdUnidadSuperficieCosechada')
CREATE  INDEX [IX_Cosechas_IdUnidadSuperficieCosechada] ON Cosechas (IdUnidadSuperficieCosechada);
GO


-- ============================================
-- ÍNDICES UNIDADES DE MEDIDA
-- ============================================

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_UnidadesMedida_Categoria')
CREATE  INDEX [IX_UnidadesMedida_Categoria] ON UnidadesMedida (Categoria);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_UnidadesMedida_DimensionBase')
CREATE  INDEX [IX_UnidadesMedida_DimensionBase] ON UnidadesMedida (DimensionBase);
GO



-- ============================================
-- ÍNDICES SATELITES
-- ============================================

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_IndicesSatelitales_Lote_Fecha')
CREATE NONCLUSTERED  INDEX [IX_IndicesSatelitales_Lote_Fecha] ON [dbo].[IndicesSatelitales] ([IdLote], [FechaCaptura] DESC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_IndicesSatelitales_Licencia')
CREATE NONCLUSTERED  INDEX [IX_IndicesSatelitales_Licencia] ON [dbo].[IndicesSatelitales] ([IdLicencia]);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_IndicesSatelitales_FechaCaptura')
CREATE NONCLUSTERED  INDEX [IX_IndicesSatelitales_FechaCaptura] ON [dbo].[IndicesSatelitales] ([FechaCaptura]);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_LotesGeometria_Lote')
   CREATE NONCLUSTERED INDEX [IX_LotesGeometria_Lote]
        ON [dbo].[LotesGeometria] ([IdLote]);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_LogsConsultasSatelitales_Fecha')
CREATE NONCLUSTERED  INDEX [IX_LogsConsultasSatelitales_Fecha] ON [dbo].[LogsConsultasSatelitales] ([FechaConsulta] DESC);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_LogsConsultasSatelitales_Lote')
CREATE NONCLUSTERED  INDEX [IX_LogsConsultasSatelitales_Lote] ON [dbo].[LogsConsultasSatelitales] ([IdLote]);
GO    
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_LogsConsultasSatelitales_Tipo')
CREATE NONCLUSTERED  INDEX [IX_LogsConsultasSatelitales_Tipo] ON [dbo].[LogsConsultasSatelitales] ([TipoConsulta]);
GO    
    -- Índice para GetLotesPendientesAsync (filtra por exitoso + licencia)
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_LogsConsultasSatelitales_Licencia_Exitoso')
CREATE NONCLUSTERED  INDEX [IX_LogsConsultasSatelitales_Licencia_Exitoso] ON [dbo].[LogsConsultasSatelitales] ([IdLicencia], [Exitoso])
        INCLUDE ([IdLote], [FechaConsulta]);
GO

-- Registro público y auditoría de mails
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_TokensUsuario_TokenHash')
    CREATE UNIQUE INDEX IX_TokensUsuario_TokenHash ON dbo.TokensUsuario(TokenHash);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_TokensUsuario_IdUsuario')
    CREATE INDEX IX_TokensUsuario_IdUsuario ON dbo.TokensUsuario(IdUsuario);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_TokensUsuario_IdLicencia')
    CREATE INDEX IX_TokensUsuario_IdLicencia ON dbo.TokensUsuario(IdLicencia);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_EmailEnviado_Fecha' AND object_id = OBJECT_ID(N'dbo.EmailEnviado'))
    CREATE INDEX IX_EmailEnviado_Fecha ON dbo.EmailEnviado(Fecha);
GO

-- Lluvia automática y avisos
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_RegistrosClima_ClaveExterna' AND object_id = OBJECT_ID(N'dbo.RegistrosClima'))
    CREATE UNIQUE INDEX UX_RegistrosClima_ClaveExterna ON dbo.RegistrosClima(ClaveExterna) WHERE ClaveExterna IS NOT NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_RegistrosClima_IdCampo_Fecha' AND object_id = OBJECT_ID(N'dbo.RegistrosClima'))
    CREATE INDEX IX_RegistrosClima_IdCampo_Fecha ON dbo.RegistrosClima(IdCampo, Fecha);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Notificaciones_IdLicencia' AND object_id = OBJECT_ID(N'dbo.Notificaciones'))
    CREATE INDEX IX_Notificaciones_IdLicencia ON dbo.Notificaciones(IdLicencia);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Notificaciones_IdUsuario_Leida' AND object_id = OBJECT_ID(N'dbo.Notificaciones'))
    CREATE INDEX IX_Notificaciones_IdUsuario_Leida ON dbo.Notificaciones(IdUsuario, Leida);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_Notificaciones_IdLicencia_IdUsuario_Tipo_FechaReferencia' AND object_id = OBJECT_ID(N'dbo.Notificaciones'))
    CREATE UNIQUE INDEX UX_Notificaciones_IdLicencia_IdUsuario_Tipo_FechaReferencia ON dbo.Notificaciones(IdLicencia, IdUsuario, Tipo, FechaReferencia);
GO

-- Precio de grano por campania y cultivo
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_PreciosGrano_IdLicencia_IdCampania_IdCultivo' AND object_id = OBJECT_ID(N'dbo.PreciosGrano'))
    CREATE UNIQUE INDEX UX_PreciosGrano_IdLicencia_IdCampania_IdCultivo ON dbo.PreciosGrano(IdLicencia, IdCampania, IdCultivo);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_PreciosGrano_IdLicencia' AND object_id = OBJECT_ID(N'dbo.PreciosGrano'))
    CREATE INDEX IX_PreciosGrano_IdLicencia ON dbo.PreciosGrano(IdLicencia);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_PreciosGrano_IdLicencia_IdCampania' AND object_id = OBJECT_ID(N'dbo.PreciosGrano'))
    CREATE INDEX IX_PreciosGrano_IdLicencia_IdCampania ON dbo.PreciosGrano(IdLicencia, IdCampania);
GO

-- Marca del asesor y enlaces públicos del cierre
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_MarcasAsesor_IdLicencia' AND object_id = OBJECT_ID(N'dbo.MarcasAsesor'))
    CREATE UNIQUE INDEX UX_MarcasAsesor_IdLicencia ON dbo.MarcasAsesor(IdLicencia);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_ReportesCompartidos_TokenHash' AND object_id = OBJECT_ID(N'dbo.ReportesCompartidos'))
    CREATE UNIQUE INDEX UX_ReportesCompartidos_TokenHash ON dbo.ReportesCompartidos(TokenHash);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ReportesCompartidos_IdLicencia' AND object_id = OBJECT_ID(N'dbo.ReportesCompartidos'))
    CREATE INDEX IX_ReportesCompartidos_IdLicencia ON dbo.ReportesCompartidos(IdLicencia);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ReportesCompartidos_IdLicencia_IdCampania' AND object_id = OBJECT_ID(N'dbo.ReportesCompartidos'))
    CREATE INDEX IX_ReportesCompartidos_IdLicencia_IdCampania ON dbo.ReportesCompartidos(IdLicencia, IdCampania);
GO

-- Operaciones idempotentes (sincronización offline)
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_OperacionesIdempotentes_IdLicencia_ClaveIdempotencia' AND object_id = OBJECT_ID(N'dbo.OperacionesIdempotentes'))
    DROP INDEX UX_OperacionesIdempotentes_IdLicencia_ClaveIdempotencia ON dbo.OperacionesIdempotentes;
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_OperacionesIdempotentes_IdLicencia_Tipo_ClaveIdempotencia' AND object_id = OBJECT_ID(N'dbo.OperacionesIdempotentes'))
    CREATE UNIQUE INDEX UX_OperacionesIdempotentes_IdLicencia_Tipo_ClaveIdempotencia ON dbo.OperacionesIdempotentes(IdLicencia, Tipo, ClaveIdempotencia);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_OperacionesIdempotentes_IdLicencia' AND object_id = OBJECT_ID(N'dbo.OperacionesIdempotentes'))
    CREATE INDEX IX_OperacionesIdempotentes_IdLicencia ON dbo.OperacionesIdempotentes(IdLicencia);
GO

-- Ola 2: stock, depósitos, productos, movimientos y compras
IF OBJECT_ID(N'dbo.Depositos', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Depositos_IdLicencia' AND object_id = OBJECT_ID(N'dbo.Depositos'))
    CREATE INDEX IX_Depositos_IdLicencia ON dbo.Depositos(IdLicencia);
GO
IF OBJECT_ID(N'dbo.Depositos', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_Depositos_IdLicencia_Predeterminado' AND object_id = OBJECT_ID(N'dbo.Depositos'))
    CREATE UNIQUE INDEX UX_Depositos_IdLicencia_Predeterminado ON dbo.Depositos(IdLicencia) WHERE EsPredeterminado = 1;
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
IF OBJECT_ID(N'dbo.StockProductoDeposito', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_StockProductoDeposito_IdLicencia_IdProducto_IdDeposito' AND object_id = OBJECT_ID(N'dbo.StockProductoDeposito'))
    CREATE UNIQUE INDEX UX_StockProductoDeposito_IdLicencia_IdProducto_IdDeposito ON dbo.StockProductoDeposito(IdLicencia, IdProducto, IdDeposito);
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
IF OBJECT_ID(N'dbo.ComprasProducto', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ComprasProducto_IdLicencia' AND object_id = OBJECT_ID(N'dbo.ComprasProducto'))
    CREATE INDEX IX_ComprasProducto_IdLicencia ON dbo.ComprasProducto(IdLicencia);
GO
IF OBJECT_ID(N'dbo.ComprasProducto', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ComprasProducto_IdLicencia_IdCampania' AND object_id = OBJECT_ID(N'dbo.ComprasProducto'))
    CREATE INDEX IX_ComprasProducto_IdLicencia_IdCampania ON dbo.ComprasProducto(IdLicencia, IdCampania);
GO
IF OBJECT_ID(N'dbo.ComprasProducto', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ComprasProducto_IdGasto' AND object_id = OBJECT_ID(N'dbo.ComprasProducto'))
    CREATE INDEX IX_ComprasProducto_IdGasto ON dbo.ComprasProducto(IdGasto);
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


-- Ola 3/4: granos, portal público y consola SuperAdmin
IF OBJECT_ID(N'dbo.PreciosMercadoGrano', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_PreciosMercadoGrano_Fecha_Cultivo_Plaza_Fuente' AND object_id = OBJECT_ID(N'dbo.PreciosMercadoGrano'))
    CREATE UNIQUE INDEX UX_PreciosMercadoGrano_Fecha_Cultivo_Plaza_Fuente ON dbo.PreciosMercadoGrano(Fecha, Cultivo, Plaza, Fuente);
GO
IF OBJECT_ID(N'dbo.PreciosMercadoGrano', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_PreciosMercadoGrano_Cultivo_Plaza' AND object_id = OBJECT_ID(N'dbo.PreciosMercadoGrano'))
    CREATE INDEX IX_PreciosMercadoGrano_Cultivo_Plaza ON dbo.PreciosMercadoGrano(Cultivo, Plaza);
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
IF OBJECT_ID(N'dbo.EnlacesPortalPublico', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_EnlacesPortalPublico_TokenHash' AND object_id = OBJECT_ID(N'dbo.EnlacesPortalPublico'))
    CREATE UNIQUE INDEX UX_EnlacesPortalPublico_TokenHash ON dbo.EnlacesPortalPublico(TokenHash);
GO
IF OBJECT_ID(N'dbo.EnlacesPortalPublico', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_EnlacesPortalPublico_IdLicencia' AND object_id = OBJECT_ID(N'dbo.EnlacesPortalPublico'))
    CREATE INDEX IX_EnlacesPortalPublico_IdLicencia ON dbo.EnlacesPortalPublico(IdLicencia);
GO
IF OBJECT_ID(N'dbo.EnlacesPortalPublico', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_EnlacesPortalPublico_IdLicencia_IdCampania' AND object_id = OBJECT_ID(N'dbo.EnlacesPortalPublico'))
    CREATE INDEX IX_EnlacesPortalPublico_IdLicencia_IdCampania ON dbo.EnlacesPortalPublico(IdLicencia, IdCampania);
GO
IF OBJECT_ID(N'dbo.NotasLicencia', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_NotasLicencia_IdLicencia' AND object_id = OBJECT_ID(N'dbo.NotasLicencia'))
    CREATE INDEX IX_NotasLicencia_IdLicencia ON dbo.NotasLicencia(IdLicencia);
GO
IF OBJECT_ID(N'dbo.AuditoriaAdmin', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AuditoriaAdmin_IdLicenciaAfectada' AND object_id = OBJECT_ID(N'dbo.AuditoriaAdmin'))
    CREATE INDEX IX_AuditoriaAdmin_IdLicenciaAfectada ON dbo.AuditoriaAdmin(IdLicenciaAfectada);
GO
IF OBJECT_ID(N'dbo.AuditoriaAdmin', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AuditoriaAdmin_Fecha' AND object_id = OBJECT_ID(N'dbo.AuditoriaAdmin'))
    CREATE INDEX IX_AuditoriaAdmin_Fecha ON dbo.AuditoriaAdmin(Fecha);
GO

-- Ola 3: fotos opcionales por operación offline
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_AdjuntoOperacion_IdLicencia_TipoEntidad_IdEntidad' AND object_id = OBJECT_ID(N'dbo.AdjuntoOperacion'))
    AND OBJECT_ID(N'dbo.AdjuntoOperacion', N'U') IS NOT NULL
    CREATE UNIQUE INDEX UX_AdjuntoOperacion_IdLicencia_TipoEntidad_IdEntidad ON dbo.AdjuntoOperacion(IdLicencia, TipoEntidad, IdEntidad);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AdjuntoOperacion_IdLicencia' AND object_id = OBJECT_ID(N'dbo.AdjuntoOperacion'))
    AND OBJECT_ID(N'dbo.AdjuntoOperacion', N'U') IS NOT NULL
    CREATE INDEX IX_AdjuntoOperacion_IdLicencia ON dbo.AdjuntoOperacion(IdLicencia);
GO

