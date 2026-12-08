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
    base ni miembro de db_owner: los owners y sysadmin evitan RLS.
  * Cambiar la contraseña de ejemplo antes de ejecutar.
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
   1. Login y usuario dedicados (permisos mínimos, sin ownership)
   ------------------------------------------------------------------ */
DECLARE @appLogin SYSNAME = N'agroform_app';
DECLARE @appPassword NVARCHAR(128) = N'CAMBIAR_ESTA_CLAVE_ANTES_DE_EJECUTAR';

IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = @appLogin)
BEGIN
    EXEC(N'CREATE LOGIN ' + QUOTENAME(@appLogin)
        + N' WITH PASSWORD = ' + QUOTENAME(@appPassword, '''')
        + N', CHECK_POLICY = OFF, CHECK_EXPIRATION = OFF;');
    -- CHECK_POLICY = OFF solo para no fallar con la clave de ejemplo.
    -- Al definir la clave real, volver a CHECK_POLICY = ON.
END
GO

DECLARE @appLogin SYSNAME = N'agroform_app';

IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = @appLogin)
BEGIN
    EXEC(N'CREATE USER ' + QUOTENAME(@appLogin) + N' FOR LOGIN ' + QUOTENAME(@appLogin) + N';');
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
    EXEC(N'ALTER ROLE agroform_app_role ADD MEMBER ' + QUOTENAME(@appLogin) + N';');
END
GO

GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::dbo TO agroform_app_role;
GRANT EXECUTE ON SCHEMA::dbo TO agroform_app_role;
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
            REFERENCES dbo.Licencias(Id);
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

-- Entidades estrictas: la fila pertenece a una única licencia.
CREATE OR ALTER FUNCTION dbo.fn_TenantStrictPredicate(@IdLicencia INT)
RETURNS TABLE
WITH SCHEMABINDING
AS
RETURN
    SELECT 1 AS [Resultado]
    WHERE @IdLicencia = CAST(SESSION_CONTEXT(N'IdLicencia') AS INT)
       OR CAST(SESSION_CONTEXT(N'EsSistema') AS INT) = 1;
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
       OR CAST(SESSION_CONTEXT(N'EsSistema') AS INT) = 1;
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
    WHERE CAST(SESSION_CONTEXT(N'EsSistema') AS INT) = 1
       OR @IdLicencia = CAST(SESSION_CONTEXT(N'IdLicencia') AS INT);
GO

/* ------------------------------------------------------------------
   4. Política de seguridad
   ------------------------------------------------------------------ */
IF EXISTS (SELECT 1 FROM sys.security_policies WHERE name = N'TenantPolicy')
    DROP SECURITY POLICY dbo.TenantPolicy;
GO

CREATE SECURITY POLICY dbo.TenantPolicy
    ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.PagoLicencias,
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

    -- Escrituras: ninguna fila puede nacer ni quedar asignada a otra
    -- licencia fuera de un scope de sistema (INSERT/UPDATE).
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.PagoLicencias AFTER INSERT, UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Campos AFTER INSERT, UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Campanias AFTER INSERT, UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Lotes AFTER INSERT, UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.CicloCultivos AFTER INSERT, UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Siembras AFTER INSERT, UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Riegos AFTER INSERT, UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Fertilizaciones AFTER INSERT, UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Pulverizaciones AFTER INSERT, UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Monitoreos AFTER INSERT, UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.AnalisisSuelos AFTER INSERT, UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Cosechas AFTER INSERT, UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.OtrasLabores AFTER INSERT, UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Acopios AFTER INSERT, UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.RegistrosClima AFTER INSERT, UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Gastos AFTER INSERT, UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.ReporteCierreCampania AFTER INSERT, UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.LicenciasCultivos AFTER INSERT, UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.LicenciasCatalogos AFTER INSERT, UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.IndicesSatelitales AFTER INSERT, UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.LotesGeometria AFTER INSERT, UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.LogsConsultasSatelitales AFTER INSERT, UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Cultivos AFTER INSERT, UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Catalogos AFTER INSERT, UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.EstadosFenologicos AFTER INSERT, UPDATE,
    ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.Usuarios AFTER INSERT, UPDATE
    WITH (STATE = ON);
GO

PRINT 'RLS de AgroForm aplicado. Verificar que ConnectionStrings:SQL use el login agroform_app.';
GO

/*
=====================================================================
  NOTAS OPERATIVAS
=====================================================================

  1. Jobs externos (n8n / scheduler satelital)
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

  5. Límite conocido de RLS
        BLOCK PREDICATE cubre INSERT y UPDATE. SQL Server no ofrece un
        block predicate para DELETE: el FILTER PREDICATE impide borrar filas
        que la sesión no puede ver, pero un usuario de licencia sí ve los
        registros globales (IdLicencia NULL) y podría borrarlos con SQL
        crudo. La aplicación lo bloquea en AppDbContext y ServiceBase; si se
        necesita cerrarlo también en SQL, agregar un trigger AFTER DELETE
        sobre las tablas opcionales.
=====================================================================
*/
