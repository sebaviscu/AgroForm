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

