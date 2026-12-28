/*
=====================================================================
  AgroForm - Row-Level Security (RLS) y login dedicado de aplicación
=====================================================================

  Objetivo: segunda capa de aislamiento multi-licencia. La primera capa
  son los query filters de EF Core (AppDbContext); esta capa impide que
  un bug de aplicación, una consulta cruda o una inyección SQL lean o
  escriban filas de otra licencia.

  IMPORTANTE
  ----------
  * Ejecutar este script con una cuenta administradora (dbo/sysadmin),
    NO con el login de la aplicación.
  * La cadena ConnectionStrings:SQL de la aplicación debe apuntar al
    login agroform_app creado aquí. Ese login NO debe ser owner de la
    base, miembro de db_owner, de agroform_system_role ni de sysadmin:
    esos privilegios evitan RLS. El script lo verifica y aborta.
  * Las claves NO se versionan. Reemplazá los placeholders
    CAMBIAR_ESTA_CLAVE_ANTES_DE_EJECUTAR (agroform_app) y
    CAMBIAR_ESTA_CLAVE_SYSTEM_ANTES_DE_EJECUTAR (agroform_system) antes
    de ejecutar, o inyectalas desde el pipeline de secretos. La
    validación se repite antes de cada CREATE LOGIN: cada batch vuelve a
    declarar la variable y aborta si quedó el placeholder o la clave
    tiene menos de 12 caracteres, aunque se haya reemplazado solo el
    bloque 0. El bloque 0 además exige que ambas claves sean distintas.
    Nunca se imprimen claves.
  * Los logins se crean con CHECK_POLICY = ON (contraseñas complejas) y
    CHECK_EXPIRATION = OFF: son cuentas de servicio que rotan con el
    runbook de secretos, no por expiración automática. Si el login ya
    existe, el script no rota su clave; usá ALTER LOGIN y el runbook.
  * La política aplica FILTER de lectura y BLOCK en INSERT, UPDATE y
    DELETE (BEFORE DELETE): un DELETE fuera de la licencia de la sesión
    o de un scope de sistema se rechaza con error.
  * El interceptor TenantSessionContextInterceptor publica en cada
    conexión:
        SESSION_CONTEXT('IdLicencia') = licencia activa (o NULL)
        SESSION_CONTEXT('EsSistema')  = 1 dentro de un scope de sistema
  * Sin scope activo el predicado no devuelve filas (fail-closed).

  Usuarios: también tiene RLS estricta. El login resuelve el usuario por
  email dentro de un scope de sistema (SESSION_CONTEXT('EsSistema') = 1),
  y después solo ve su propia licencia. Ver nota al final.
=====================================================================
*/

USE AgroForm;
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

/* ------------------------------------------------------------------
   0. Claves obligatorias (no se imprimen)
   Las variables se completan reemplazando los placeholders o
   inyectando el valor desde el pipeline de secretos. Este bloque es el
   chequeo temprano; como GO cierra el batch, cada bloque que crea un
   login repite la validación sobre su propia variable.
   ------------------------------------------------------------------ */
DECLARE @appPassword NVARCHAR(128) = N'CAMBIAR_ESTA_CLAVE_ANTES_DE_EJECUTAR';
DECLARE @systemPassword NVARCHAR(128) = N'CAMBIAR_ESTA_CLAVE_SYSTEM_ANTES_DE_EJECUTAR';

IF CHARINDEX(N'CAMBIAR_ESTA_CLAVE', @appPassword) > 0
   OR CHARINDEX(N'CAMBIAR_ESTA_CLAVE', @systemPassword) > 0
   OR LEN(@appPassword) < 12
   OR LEN(@systemPassword) < 12
   OR @appPassword = @systemPassword
BEGIN
    ;THROW 51000, N'Definí claves robustas (12+ caracteres y distintas) para agroform_app y agroform_system: reemplazá los placeholders del script o inyectalas desde el gestor de secretos.', 1;
END
GO

/* ------------------------------------------------------------------
   1. Login y usuario dedicados (permisos mínimos, sin ownership)
   La validación se repite en este batch: GO cerró el batch 0 y acá se
   vuelve a declarar @appPassword, así que reemplazar solo el bloque 0
   no alcanza para llegar al CREATE LOGIN con una clave real.
   ------------------------------------------------------------------ */
DECLARE @appLogin SYSNAME = N'agroform_app';
DECLARE @appPassword NVARCHAR(128) = N'CAMBIAR_ESTA_CLAVE_ANTES_DE_EJECUTAR';

IF CHARINDEX(N'CAMBIAR_ESTA_CLAVE', @appPassword) > 0
   OR LEN(@appPassword) < 12
BEGIN
    ;THROW 51003, N'La clave de agroform_app sigue siendo el placeholder o tiene menos de 12 caracteres: reemplazala en este bloque antes de ejecutar.', 1;
END

IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = @appLogin)
BEGIN
    DECLARE @sqlLogin NVARCHAR(MAX) =
        N'CREATE LOGIN ' + QUOTENAME(@appLogin)
        + N' WITH PASSWORD = ' + QUOTENAME(@appPassword, '''')
        + N', CHECK_POLICY = ON, CHECK_EXPIRATION = OFF;';
    EXEC sys.sp_executesql @sqlLogin;
END
ELSE
BEGIN
    -- No se rota la clave acá para no romper un ambiente en uso: si el
    -- login viene de una ejecución anterior, rotala con ALTER LOGIN y
    -- el runbook de secretos.
    DECLARE @sqlPolicy NVARCHAR(MAX) =
        N'ALTER LOGIN ' + QUOTENAME(@appLogin)
        + N' WITH CHECK_POLICY = ON, CHECK_EXPIRATION = OFF;';
    EXEC sys.sp_executesql @sqlPolicy;
END

-- Un login de aplicación que sea owner de la base o sysadmin evita RLS.
IF EXISTS (SELECT 1 FROM sys.databases WHERE name = DB_NAME() AND SUSER_SNAME(owner_sid) = @appLogin)
   OR IS_SRVROLEMEMBER(N'sysadmin', @appLogin) = 1
BEGIN
    ;THROW 51001, N'El login de aplicación es owner de la base o sysadmin y evita RLS. Corregí el ownership/rol antes de continuar.', 1;
END
GO

DECLARE @appLogin SYSNAME = N'agroform_app';

IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = @appLogin)
BEGIN
    DECLARE @sqlUser NVARCHAR(MAX) =
        N'CREATE USER ' + QUOTENAME(@appLogin) + N' FOR LOGIN ' + QUOTENAME(@appLogin) + N';';
    EXEC sys.sp_executesql @sqlUser;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'agroform_app_role')
    CREATE ROLE agroform_app_role;
GO

DECLARE @appLogin SYSNAME = N'agroform_app';
IF NOT EXISTS (
    SELECT 1
    FROM sys.database_role_members drm
    INNER JOIN sys.database_principals r ON r.principal_id = drm.role_principal_id
    INNER JOIN sys.database_principals m ON m.principal_id = drm.member_principal_id
    WHERE r.name = N'agroform_app_role' AND m.name = @appLogin)
BEGIN
    DECLARE @sqlRole NVARCHAR(MAX) =
        N'ALTER ROLE agroform_app_role ADD MEMBER ' + QUOTENAME(@appLogin) + N';';
    EXEC sys.sp_executesql @sqlRole;
END
GO

-- T2.4: permisos por tabla para el login de aplicación. Se revoca el grant
-- amplio sobre todo el esquema y se otorga sólo lo necesario: DML sobre
-- tablas de tenant/propias, lectura de catálogos globales (incluidas Monedas
-- y TiposActividad) y escritura mínima de auditoría. Las tablas nuevas de
-- sistema (Licencias/ApiKeys) y los catálogos globales se escriben únicamente
-- dentro de un scope de sistema (login agroform_system).
REVOKE SELECT, INSERT, UPDATE, DELETE ON SCHEMA::dbo FROM agroform_app_role;
GO

GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.PagoLicencias TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.Campos TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.Campanias TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.Lotes TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.CicloCultivos TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.Siembras TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.Riegos TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.Fertilizaciones TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.Pulverizaciones TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.Monitoreos TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.AnalisisSuelos TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.Cosechas TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.OtrasLabores TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.Acopios TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.RegistrosClima TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.Notificaciones TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.Gastos TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.ReporteCierreCampania TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.LicenciasCultivos TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.LicenciasCatalogos TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.IndicesSatelitales TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.LotesGeometria TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.LogsConsultasSatelitales TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.Usuarios TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.TokensUsuario TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.PreciosGrano TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.MarcasAsesor TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.AdjuntoOperacion TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.ReportesCompartidos TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.SuscripcionesMercadoPago TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.PagosSuscripcion TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.Cultivos TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.Catalogos TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.EstadosFenologicos TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.Depositos TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.Productos TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.StockProductoDeposito TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.MovimientosStock TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.ComprasProducto TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.CompraProductoDetalle TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.VentasGrano TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.EnlacesPortalPublico TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.NotasLicencia TO agroform_app_role;
-- Fase 2: captura conversacional, alertas/push, órdenes de trabajo,
-- documentos extraídos, importación de mapas y cartera de asesores.
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.VinculosWhatsApp TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.CapturasEntrantes TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.ConsumosServicio TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.ReglasAlerta TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.PreferenciasAlertaUsuario TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.AlertasEnviadas TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.SuscripcionesPush TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.OrdenesTrabajo TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.OrdenesTrabajoDetalle TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.EnlacesOrdenTrabajo TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.DocumentosExtraidos TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.ImportacionesMapa TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.MapasLoteResumen TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.ClientesAsesor TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.MarcasClienteAsesor TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.AdjuntosOrdenTrabajo TO agroform_app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.AuditoriasExportacion TO agroform_app_role;
-- Cola global system-only: el rol de app no tiene DML (se usa vía SQLSystem);
-- se revoca explícitamente para bases donde una versión previa lo hubiera otorgado.
REVOKE SELECT, INSERT, UPDATE, DELETE ON dbo.MensajesWebhookWhatsApp TO agroform_app_role;

-- Catálogos/configuración de sólo lectura para la aplicación.
GRANT SELECT ON dbo.Licencias TO agroform_app_role;
GRANT SELECT ON dbo.PlanesLicencia TO agroform_app_role;
GRANT SELECT ON dbo.PreciosMercadoGrano TO agroform_app_role;
GRANT SELECT ON dbo.Monedas TO agroform_app_role;
GRANT SELECT ON dbo.TiposActividad TO agroform_app_role;
GRANT SELECT ON dbo.UnidadesMedida TO agroform_app_role;
GRANT SELECT ON dbo.CamposLaborUnidad TO agroform_app_role;
GRANT SELECT ON dbo.CamposLaborUnidadPermitida TO agroform_app_role;

-- Auditoría de mails: tabla global sensible. Sólo se accede dentro de un
-- scope de sistema (login agroform_system); se revoca el grant por tabla
-- para que el script sea idempotente sobre bases ya desplegadas.
REVOKE SELECT, INSERT, UPDATE, DELETE ON dbo.EmailEnviado FROM agroform_app_role;

-- Las API keys se consultan sólo dentro de scope de sistema; el rol de app
-- conserva SELECT para que RLS siga siendo la barrera si se consulta desde
-- una sesión de licencia, pero no puede crear, modificar ni borrar claves.
GRANT SELECT ON dbo.ApiKeysLicencia TO agroform_app_role;

-- Tabla opcional de idempotencia offline (si la migración ya la creó).
IF OBJECT_ID(N'dbo.OperacionesIdempotentes', N'U') IS NOT NULL
    GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.OperacionesIdempotentes TO agroform_app_role;

GRANT EXECUTE ON SCHEMA::dbo TO agroform_app_role;

-- Permiso de metadata (no de datos) para que la guardia runtime pueda leer
-- sys.security_policies y verificar que TenantPolicy existe y está habilitada.
-- No habilita DML ni modifica la RLS; el fallback conductual del guardia
-- sigue funcionando si una base conserva la política anterior sin este grant.
GRANT VIEW DEFINITION TO agroform_app_role;
GO

/* ------------------------------------------------------------------
   El login de aplicación tampoco puede quedar en db_owner ni en
   agroform_system_role: ambos roles evitan RLS. Se quita la membresía
   si existe y, si no se pudo corregir, se aborta.
   ------------------------------------------------------------------ */
DECLARE @appLogin SYSNAME = N'agroform_app';
DECLARE @sqlQuitarRol NVARCHAR(MAX) = N'';

SELECT @sqlQuitarRol = @sqlQuitarRol
    + N'ALTER ROLE ' + QUOTENAME(r.name) + N' DROP MEMBER ' + QUOTENAME(m.name) + N';'
FROM sys.database_role_members drm
INNER JOIN sys.database_principals r ON r.principal_id = drm.role_principal_id
INNER JOIN sys.database_principals m ON m.principal_id = drm.member_principal_id
WHERE m.name = @appLogin
  AND r.name IN (N'db_owner', N'agroform_system_role');

IF LEN(@sqlQuitarRol) > 0
BEGIN
    EXEC sys.sp_executesql @sqlQuitarRol;
    PRINT N'Se quitó el login de aplicación de db_owner/agroform_system_role.';
END

IF EXISTS (
        SELECT 1
        FROM sys.database_role_members drm
        INNER JOIN sys.database_principals r ON r.principal_id = drm.role_principal_id
        INNER JOIN sys.database_principals m ON m.principal_id = drm.member_principal_id
        WHERE m.name = @appLogin
          AND r.name IN (N'db_owner', N'agroform_system_role'))
BEGIN
    ;THROW 51002, N'El login de aplicación sigue siendo miembro de db_owner/agroform_system_role y evita RLS. Corregilo antes de continuar.', 1;
END
GO

/* ------------------------------------------------------------------
   Login de sistema: solo se usa dentro de un BeginSystemScope.
   El rol agroform_system_role es el que habilita el bypass de RLS;
   el login de aplicación nunca pertenece a este rol.
   Igual que en el bloque 1, la clave se valida en este batch antes de
   usarla: GO no conserva las variables del bloque 0.
   ------------------------------------------------------------------ */
DECLARE @systemLogin SYSNAME = N'agroform_system';
DECLARE @systemPassword NVARCHAR(128) = N'CAMBIAR_ESTA_CLAVE_SYSTEM_ANTES_DE_EJECUTAR';

IF CHARINDEX(N'CAMBIAR_ESTA_CLAVE', @systemPassword) > 0
   OR LEN(@systemPassword) < 12
BEGIN
    ;THROW 51004, N'La clave de agroform_system sigue siendo el placeholder o tiene menos de 12 caracteres: reemplazala en este bloque antes de ejecutar.', 1;
END

IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = @systemLogin)
BEGIN
    DECLARE @sqlSystemLogin NVARCHAR(MAX) =
        N'CREATE LOGIN ' + QUOTENAME(@systemLogin)
        + N' WITH PASSWORD = ' + QUOTENAME(@systemPassword, '''')
        + N', CHECK_POLICY = ON, CHECK_EXPIRATION = OFF;';
    EXEC sys.sp_executesql @sqlSystemLogin;
END
ELSE
BEGIN
    -- Igual que con el login de aplicación: la rotación de la clave es
    -- un paso operativo aparte, no parte de este script.
    DECLARE @sqlSystemPolicy NVARCHAR(MAX) =
        N'ALTER LOGIN ' + QUOTENAME(@systemLogin)
        + N' WITH CHECK_POLICY = ON, CHECK_EXPIRATION = OFF;';
    EXEC sys.sp_executesql @sqlSystemPolicy;
END
GO

DECLARE @systemLogin SYSNAME = N'agroform_system';

IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = @systemLogin)
BEGIN
    DECLARE @sqlSystemUser NVARCHAR(MAX) =
        N'CREATE USER ' + QUOTENAME(@systemLogin) + N' FOR LOGIN ' + QUOTENAME(@systemLogin) + N';';
    EXEC sys.sp_executesql @sqlSystemUser;
END

IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'agroform_system_role')
    CREATE ROLE agroform_system_role;

IF NOT EXISTS (
    SELECT 1
    FROM sys.database_role_members drm
    INNER JOIN sys.database_principals r ON r.principal_id = drm.role_principal_id
    INNER JOIN sys.database_principals m ON m.principal_id = drm.member_principal_id
    WHERE r.name = N'agroform_system_role' AND m.name = @systemLogin)
BEGIN
    DECLARE @sqlSystemRole NVARCHAR(MAX) =
        N'ALTER ROLE agroform_system_role ADD MEMBER ' + QUOTENAME(@systemLogin) + N';';
    EXEC sys.sp_executesql @sqlSystemRole;
END

GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::dbo TO agroform_system_role;
GRANT EXECUTE ON SCHEMA::dbo TO agroform_system_role;
GO

/* ------------------------------------------------------------------
   2. Completar IdLicencia en tablas satelitales
   ------------------------------------------------------------------ */
IF COL_LENGTH('dbo.LotesGeometria', 'IdLicencia') IS NULL
    ALTER TABLE dbo.LotesGeometria ADD IdLicencia INT NULL;
GO

UPDATE g
SET g.IdLicencia = l.IdLicencia
FROM dbo.LotesGeometria g
INNER JOIN dbo.Lotes l ON l.Id = g.IdLote
WHERE g.IdLicencia IS NULL;
GO

UPDATE i
SET i.IdLicencia = l.IdLicencia
FROM dbo.IndicesSatelitales i
INNER JOIN dbo.Lotes l ON l.Id = i.IdLote
WHERE i.IdLicencia IS NULL;
GO

UPDATE lc
SET lc.IdLicencia = l.IdLicencia
FROM dbo.LogsConsultasSatelitales lc
INNER JOIN dbo.Lotes l ON l.Id = lc.IdLote
WHERE lc.IdLicencia IS NULL;
GO

-- Los estados fenológicos de cultivos propios deben seguir la licencia del
-- cultivo; los de cultivos globales quedan globales (IdLicencia NULL).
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

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_LotesGeometria_Licencias')
    ALTER TABLE dbo.LotesGeometria
        ADD CONSTRAINT FK_LotesGeometria_Licencias FOREIGN KEY (IdLicencia)
            REFERENCES dbo.Licencias(Id);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_LotesGeometria_IdLicencia')
    CREATE INDEX IX_LotesGeometria_IdLicencia ON dbo.LotesGeometria(IdLicencia);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_IndicesSatelitales_IdLicencia')
    CREATE INDEX IX_IndicesSatelitales_IdLicencia ON dbo.IndicesSatelitales(IdLicencia);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_LogsConsultasSatelitales_IdLicencia')
    CREATE INDEX IX_LogsConsultasSatelitales_IdLicencia ON dbo.LogsConsultasSatelitales(IdLicencia);
GO

/* ------------------------------------------------------------------
   3. Funciones de predicado
   ------------------------------------------------------------------ */

-- La política debe liberarse antes de recrear las funciones: una función
-- referenciada por una política con SCHEMABINDING no se puede ALTER.
IF EXISTS (SELECT 1 FROM sys.security_policies WHERE name = N'TenantPolicy')
    DROP SECURITY POLICY dbo.TenantPolicy;
GO

-- Entidades estrictas: la fila pertenece a una única licencia.
CREATE OR ALTER FUNCTION dbo.fn_TenantStrictPredicate(@IdLicencia INT)
RETURNS TABLE
WITH SCHEMABINDING
AS
RETURN
    SELECT 1 AS [Resultado]
    WHERE @IdLicencia = CAST(SESSION_CONTEXT(N'IdLicencia') AS INT)
       OR (CAST(SESSION_CONTEXT(N'EsSistema') AS INT) = 1
           AND (IS_ROLEMEMBER(N'agroform_system_role') = 1 OR USER_NAME() = N'agroform_system' OR IS_ROLEMEMBER(N'db_owner') = 1));
GO

-- Entidades opcionales: las filas globales (IdLicencia NULL) son visibles
-- para todas las licencias; las propias solo para su licencia.
CREATE OR ALTER FUNCTION dbo.fn_TenantOptionalPredicate(@IdLicencia INT)
RETURNS TABLE
WITH SCHEMABINDING
AS
RETURN
    SELECT 1 AS [Resultado]
    WHERE @IdLicencia IS NULL
       OR @IdLicencia = CAST(SESSION_CONTEXT(N'IdLicencia') AS INT)
       OR (CAST(SESSION_CONTEXT(N'EsSistema') AS INT) = 1
           AND (IS_ROLEMEMBER(N'agroform_system_role') = 1 OR USER_NAME() = N'agroform_system' OR IS_ROLEMEMBER(N'db_owner') = 1));
GO

-- Escrituras (INSERT/UPDATE): fuera de un scope de sistema, una fila solo
-- puede pertenecer a la licencia de la sesión. Esto impide crear filas a
-- nombre de otra licencia e incluso crear/convertir globales.
CREATE OR ALTER FUNCTION dbo.fn_TenantWritePredicate(@IdLicencia INT)
RETURNS TABLE
WITH SCHEMABINDING
AS
RETURN
    SELECT 1 AS [Resultado]
    WHERE (CAST(SESSION_CONTEXT(N'EsSistema') AS INT) = 1
           AND (IS_ROLEMEMBER(N'agroform_system_role') = 1 OR USER_NAME() = N'agroform_system' OR IS_ROLEMEMBER(N'db_owner') = 1))
       OR @IdLicencia = CAST(SESSION_CONTEXT(N'IdLicencia') AS INT);
GO

-- Licencias: tabla global sensible con columna Id. La lectura permite la
-- licencia propia (SESSION_CONTEXT('IdLicencia')) o el scope de sistema; la
-- escritura (INSERT/UPDATE/DELETE) queda reservada al scope de sistema.
CREATE OR ALTER FUNCTION dbo.fn_LicenciaReadPredicate(@IdLicencia INT)
RETURNS TABLE
WITH SCHEMABINDING
AS
RETURN
    SELECT 1 AS [Resultado]
    WHERE @IdLicencia = CAST(SESSION_CONTEXT(N'IdLicencia') AS INT)
       OR (CAST(SESSION_CONTEXT(N'EsSistema') AS INT) = 1
           AND (IS_ROLEMEMBER(N'agroform_system_role') = 1 OR USER_NAME() = N'agroform_system' OR IS_ROLEMEMBER(N'db_owner') = 1));
GO

CREATE OR ALTER FUNCTION dbo.fn_LicenciaWritePredicate(@IdLicencia INT)
RETURNS TABLE
WITH SCHEMABINDING
AS
RETURN
    SELECT 1 AS [Resultado]
    WHERE CAST(SESSION_CONTEXT(N'EsSistema') AS INT) = 1
      AND (IS_ROLEMEMBER(N'agroform_system_role') = 1 OR USER_NAME() = N'agroform_system' OR IS_ROLEMEMBER(N'db_owner') = 1);
GO

-- Tablas globales de sólo sistema (p. ej. auditoría de emails): lectura y
-- escritura requieren scope de sistema explícito.
CREATE OR ALTER FUNCTION dbo.fn_SystemOnlyPredicate(@Id BIGINT)
RETURNS TABLE
WITH SCHEMABINDING
AS
RETURN
    SELECT 1 AS [Resultado]
    WHERE CAST(SESSION_CONTEXT(N'EsSistema') AS INT) = 1
      AND (IS_ROLEMEMBER(N'agroform_system_role') = 1 OR USER_NAME() = N'agroform_system' OR IS_ROLEMEMBER(N'db_owner') = 1);
GO

/* ------------------------------------------------------------------
   4. Política de seguridad
   (La política anterior se quitó antes de recrear las funciones.)
   ------------------------------------------------------------------ */
CREATE SECURITY POLICY dbo.TenantPolicy
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.PagoLicencias,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.ApiKeysLicencia,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.Campos,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.Campanias,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.Lotes,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.CicloCultivos,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.Siembras,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.Riegos,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.Fertilizaciones,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.Pulverizaciones,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.Monitoreos,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.AnalisisSuelos,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.Cosechas,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.OtrasLabores,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.Acopios,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.RegistrosClima,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.Gastos,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.ReporteCierreCampania,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.LicenciasCultivos,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.LicenciasCatalogos,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.IndicesSatelitales,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.LotesGeometria,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.LogsConsultasSatelitales,
    ADD FILTER PREDICATE dbo.fn_TenantOptionalPredicate(IdLicencia) ON dbo.Cultivos,
    ADD FILTER PREDICATE dbo.fn_TenantOptionalPredicate(IdLicencia) ON dbo.Catalogos,
    ADD FILTER PREDICATE dbo.fn_TenantOptionalPredicate(IdLicencia) ON dbo.EstadosFenologicos,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.Usuarios,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.TokensUsuario,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.Notificaciones,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.PreciosGrano,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.MarcasAsesor,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.ReportesCompartidos,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.OperacionesIdempotentes,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.SuscripcionesMercadoPago,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.PagosSuscripcion,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.Depositos,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.Productos,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.StockProductoDeposito,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.MovimientosStock,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.ComprasProducto,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.CompraProductoDetalle,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.VentasGrano,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.EnlacesPortalPublico,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.NotasLicencia,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.AdjuntoOperacion,
    -- Fase 2: captura conversacional, alertas/push, órdenes de trabajo,
    -- documentos extraídos, importación de mapas y cartera de asesores.
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.VinculosWhatsApp,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.CapturasEntrantes,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.ConsumosServicio,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.ReglasAlerta,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.PreferenciasAlertaUsuario,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.AlertasEnviadas,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.SuscripcionesPush,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.OrdenesTrabajo,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.OrdenesTrabajoDetalle,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.EnlacesOrdenTrabajo,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.DocumentosExtraidos,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.ImportacionesMapa,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.MapasLoteResumen,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.ClientesAsesor,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.MarcasClienteAsesor,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.AdjuntosOrdenTrabajo,
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.AuditoriasExportacion,
    -- Globals sensibles: Licencias se filtra por Id propio/sistema;
    -- EmailEnviado sólo es visible dentro de un scope de sistema.
    ADD FILTER PREDICATE dbo.fn_LicenciaReadPredicate(Id) ON dbo.Licencias,
    ADD FILTER PREDICATE dbo.fn_SystemOnlyPredicate(Id) ON dbo.EmailEnviado,
    ADD FILTER PREDICATE dbo.fn_SystemOnlyPredicate(Id) ON dbo.MensajesWebhookWhatsApp,

    -- Escrituras: ninguna fila puede nacer, quedar asignada ni borrarse
    -- fuera de la licencia de la sesión o de un scope de sistema.
    -- BEFORE DELETE rechaza el borrado de filas ajenas.
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.PagoLicencias AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.PagoLicencias AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.PagoLicencias BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.ApiKeysLicencia AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.ApiKeysLicencia AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.ApiKeysLicencia BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Campos AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Campos AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Campos BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Campanias AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Campanias AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Campanias BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Lotes AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Lotes AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Lotes BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.CicloCultivos AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.CicloCultivos AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.CicloCultivos BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Siembras AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Siembras AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Siembras BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Riegos AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Riegos AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Riegos BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Fertilizaciones AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Fertilizaciones AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Fertilizaciones BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Pulverizaciones AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Pulverizaciones AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Pulverizaciones BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Monitoreos AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Monitoreos AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Monitoreos BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.AnalisisSuelos AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.AnalisisSuelos AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.AnalisisSuelos BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Cosechas AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Cosechas AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Cosechas BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.OtrasLabores AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.OtrasLabores AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.OtrasLabores BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Acopios AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Acopios AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Acopios BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.RegistrosClima AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.RegistrosClima AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.RegistrosClima BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Notificaciones AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Notificaciones AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Notificaciones BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Gastos AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Gastos AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Gastos BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.ReporteCierreCampania AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.ReporteCierreCampania AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.ReporteCierreCampania BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.LicenciasCultivos AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.LicenciasCultivos AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.LicenciasCultivos BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.LicenciasCatalogos AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.LicenciasCatalogos AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.LicenciasCatalogos BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.IndicesSatelitales AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.IndicesSatelitales AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.IndicesSatelitales BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.LotesGeometria AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.LotesGeometria AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.LotesGeometria BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.LogsConsultasSatelitales AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.LogsConsultasSatelitales AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.LogsConsultasSatelitales BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Cultivos AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Cultivos AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Cultivos BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Catalogos AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Catalogos AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Catalogos BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.EstadosFenologicos AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.EstadosFenologicos AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.EstadosFenologicos BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.TokensUsuario AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.TokensUsuario AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.TokensUsuario BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Usuarios AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Usuarios AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Usuarios BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.PreciosGrano AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.PreciosGrano AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.PreciosGrano BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.MarcasAsesor AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.MarcasAsesor AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.MarcasAsesor BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.ReportesCompartidos AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.ReportesCompartidos AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.ReportesCompartidos BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.OperacionesIdempotentes AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.OperacionesIdempotentes AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.OperacionesIdempotentes BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.SuscripcionesMercadoPago AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.SuscripcionesMercadoPago AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.SuscripcionesMercadoPago BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.PagosSuscripcion AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.PagosSuscripcion AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.PagosSuscripcion BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Depositos AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Depositos AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Depositos BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Productos AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Productos AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Productos BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.StockProductoDeposito AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.StockProductoDeposito AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.StockProductoDeposito BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.MovimientosStock AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.MovimientosStock AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.MovimientosStock BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.ComprasProducto AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.ComprasProducto AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.ComprasProducto BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.CompraProductoDetalle AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.CompraProductoDetalle AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.CompraProductoDetalle BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.VentasGrano AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.VentasGrano AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.VentasGrano BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.EnlacesPortalPublico AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.EnlacesPortalPublico AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.EnlacesPortalPublico BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.NotasLicencia AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.NotasLicencia AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.NotasLicencia BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.AdjuntoOperacion AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.AdjuntoOperacion AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.AdjuntoOperacion BEFORE DELETE,
    -- Fase 2: captura conversacional, alertas/push, órdenes de trabajo,
    -- documentos extraídos, importación de mapas y cartera de asesores.
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.VinculosWhatsApp AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.VinculosWhatsApp AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.VinculosWhatsApp BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.CapturasEntrantes AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.CapturasEntrantes AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.CapturasEntrantes BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.ConsumosServicio AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.ConsumosServicio AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.ConsumosServicio BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.ReglasAlerta AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.ReglasAlerta AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.ReglasAlerta BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.PreferenciasAlertaUsuario AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.PreferenciasAlertaUsuario AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.PreferenciasAlertaUsuario BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.AlertasEnviadas AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.AlertasEnviadas AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.AlertasEnviadas BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.SuscripcionesPush AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.SuscripcionesPush AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.SuscripcionesPush BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.OrdenesTrabajo AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.OrdenesTrabajo AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.OrdenesTrabajo BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.OrdenesTrabajoDetalle AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.OrdenesTrabajoDetalle AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.OrdenesTrabajoDetalle BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.EnlacesOrdenTrabajo AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.EnlacesOrdenTrabajo AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.EnlacesOrdenTrabajo BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.AdjuntosOrdenTrabajo AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.AdjuntosOrdenTrabajo AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.AdjuntosOrdenTrabajo BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.DocumentosExtraidos AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.DocumentosExtraidos AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.DocumentosExtraidos BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.ImportacionesMapa AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.ImportacionesMapa AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.ImportacionesMapa BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.MapasLoteResumen AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.MapasLoteResumen AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.MapasLoteResumen BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.ClientesAsesor AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.ClientesAsesor AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.ClientesAsesor BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.MarcasClienteAsesor AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.MarcasClienteAsesor AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.MarcasClienteAsesor BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.AuditoriasExportacion AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.AuditoriasExportacion AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.AuditoriasExportacion BEFORE DELETE,
    -- Escritura de Licencias y EmailEnviado: sólo scope de sistema.
    ADD BLOCK PREDICATE dbo.fn_LicenciaWritePredicate(Id) ON dbo.Licencias AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_LicenciaWritePredicate(Id) ON dbo.Licencias AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_LicenciaWritePredicate(Id) ON dbo.Licencias BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_SystemOnlyPredicate(Id) ON dbo.EmailEnviado AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_SystemOnlyPredicate(Id) ON dbo.EmailEnviado AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_SystemOnlyPredicate(Id) ON dbo.EmailEnviado BEFORE DELETE,
    ADD BLOCK PREDICATE dbo.fn_SystemOnlyPredicate(Id) ON dbo.MensajesWebhookWhatsApp AFTER INSERT,
    ADD BLOCK PREDICATE dbo.fn_SystemOnlyPredicate(Id) ON dbo.MensajesWebhookWhatsApp AFTER UPDATE,
    ADD BLOCK PREDICATE dbo.fn_SystemOnlyPredicate(Id) ON dbo.MensajesWebhookWhatsApp BEFORE DELETE
    WITH (STATE = ON);
GO

GO

PRINT 'RLS de AgroForm aplicado. Verificar que ConnectionStrings:SQL use el login agroform_app.';
GO

/*
=====================================================================
  NOTAS OPERATIVAS
=====================================================================

  1. Jobs externos (Activepieces / scheduler satelital)
     Cada conexión debe declarar su contexto antes de leer o escribir:
        EXEC sys.sp_set_session_context N'IdLicencia', <id>, 0;
     Para procesos globales:
        EXEC sys.sp_set_session_context N'EsSistema', 1, 0;
     Al insertar en LotesGeometria / IndicesSatelitales / LogsConsultasSatelitales
     es obligatorio informar IdLicencia; las filas sin licencia no son
     visibles para ninguna licencia bajo RLS.

  2. Usuarios (login)
     Tiene RLS estricta. El login resuelve el usuario por email dentro de
     un scope de sistema: `UsuarioService.GetUserByEmailAsync` abre
     `BeginSystemScope`, por lo que `SESSION_CONTEXT('EsSistema') = 1`
     durante la consulta. Fuera de ese scope, cada usuario solo ve las
     cuentas de su propia licencia. No se usa IgnoreQueryFilters en el
     código de producción.

  3. Verificación rápida
        EXEC sys.sp_set_session_context N'IdLicencia', 1, 0;
        SELECT COUNT(*) FROM dbo.Campos;          -- solo licencia 1
        SELECT COUNT(*) FROM dbo.Catalogos;       -- globales + licencia 1
        EXEC sys.sp_set_session_context N'EsSistema', 1, 0;
        SELECT COUNT(*) FROM dbo.Campos;          -- todas

  4. Rollback
        DROP SECURITY POLICY dbo.TenantPolicy;
        DROP FUNCTION dbo.fn_TenantStrictPredicate;
        DROP FUNCTION dbo.fn_TenantOptionalPredicate;
        DROP FUNCTION dbo.fn_TenantWritePredicate;
        -- (El login y los grants pueden quedar; no afectan el esquema.)

  5. Cobertura de DELETE
        La política agrega BLOCK PREDICATE ... BEFORE DELETE en cada
        tabla de tenant: un DELETE fuera de la licencia de la sesión (o
        fuera de un scope de sistema) se rechaza con error. Además, el
        FILTER PREDICATE ya oculta esas filas al DELETE, así que una
        sentencia cruda del login de aplicación no puede borrar filas de
        otra licencia. El write guard de la aplicación sigue siendo la
        primera barrera.
        TRUNCATE TABLE no pasa por RLS; el rol agroform_app_role no
        tiene permisos ALTER/DDL sobre las tablas, por lo que el login de
        aplicación no puede ejecutarlo.
        Los owners de la base y sysadmin siguen evitando RLS por diseño:
        el script verifica que agroform_app no sea owner, db_owner,
        agroform_system_role ni sysadmin.

  6. Claves de los logins
        El script no crea credenciales por defecto: exige reemplazar los
        placeholders o inyectar las claves, aborta si quedan y no las
        imprime. Si un login ya existe, no rota la clave; hacelo con
        ALTER LOGIN desde el gestor de secretos.
=====================================================================
*/
