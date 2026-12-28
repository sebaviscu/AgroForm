# Runbook de despliegue — AgroForm

- **Objetivo:** desplegar AgroForm desde cero en un ambiente nuevo, actualizar una instancia existente con el mínimo riesgo y volver atrás de forma controlada.
- **Audiencia:** Release Manager, DBA, Infraestructura/SRE y Desarrollo on-call.
- **Base:** ASP.NET Core MVC (.NET 10), SQL Server 2022, autenticación por cookie, EF Core 10, RLS por `SESSION_CONTEXT`.
- **Documentos relacionados:** [Backup y restore](runbook-backup-restore.md), [Rotación de secretos](runbook-rotacion-secretos.md), [Observabilidad](observabilidad.md), [UAT y go-live](uat-go-live.md).

> **Regla de oro:** `Script SQL/base_datos.sql` ejecuta `DROP DATABASE AgroForm`. Solo se usa en una base **nueva y descartable**. Si la base ya existe, no lo ejecutes: hacé backup y usá un script de migración revisado o un restore.

---

## 1. Ficha del despliegue

Completar en el ticket de cambio antes de empezar:

| Campo | Valor |
|---|---|
| Versión / commit | `<commit>` |
| Ambiente | `<staging / producción>` |
| Host / dominio | `<host>` |
| Base de datos | `AgroForm` en `<sql-host>` |
| Ventana | `<fecha y hora, zona America/Argentina/Buenos_Aires>` |
| Release Manager | `[completar]` |
| DBA | `[completar]` |
| Infraestructura | `[completar]` |
| ¿Base nueva o existente? | `<nueva / existente>` |
| ¿Requiere cambio de esquema? | `<sí / no>` |
| ¿Requiere rotación de secretos? | `<sí / no>` |
| Rollback probado en staging | `<sí / no / fecha>` |

---

## 2. Pre-flight: gates que deben estar verdes

No iniciar el despliegue si alguno de estos puntos falla.

### 2.1. Hosting y SQL

- [ ] SQL Server 2022 (o edición compatible con RLS) y acceso administrativo para crear logins, roles y `SECURITY POLICY`.
- [ ] La cuenta de despliegue **no** es la cuenta de la aplicación; `agroform_app` no es `db_owner` ni `sysadmin`.
- [ ] El host permite definir **variables de entorno** para el proceso de la aplicación.
- [ ] Hay un certificado TLS válido para el dominio y el binding HTTPS está configurado.
- [ ] El disco tiene espacio para publicación, logs, caché de tiles y backups.
- [ ] El backup inicial está tomado y verificado si la base ya existe.
- [ ] El monitoreo y las alertas mínimas de `observabilidad.md` están activos o hay un responsable de guardia mirando.

### 2.2. Configuración sensible

- [ ] `ConnectionStrings:SQL`/`SQLSystem`, Copernicus y `Automation:ApiKey` (global, si se usan `/api/automation/*`) están en los `appsettings*.json` locales del entorno (ignorados por Git) o en bóveda/variables de entorno; nunca versionados.
- [ ] `DataProtection__KeysPath` apunta a un directorio persistente fuera del artefacto de publicación.
- [ ] `Copernicus__TileCacheRoot` apunta a un directorio persistente y escribible.
- [ ] `Automation__ApiKey` está definida si se usan los endpoints globales `/api/automation/*` (credencial global de sistema; no se usa en frontend ni para `/satelite/*`; cada licencia tiene su API key en `dbo.ApiKeysLicencia`, creada por SuperAdmin desde `/ApiKey/Crear`).
- [ ] `Tenancy__SkipSqlGuard` está ausente o en `false` en Production/Staging (un bypass sólo se admite en Development/Testing y queda en log `Critical`).
- [ ] `Copernicus__ClientId` y `Copernicus__ClientSecret` están definidos si se usa la funcionalidad satelital.
- [ ] `ASPNETCORE_DETAILEDERRORS` está en `false` en producción.

### 2.3. Correcciones de configuración antes de publicar

Estas son brechas reales del árbol actual; no las ignores:

| Archivo / punto | Situación actual | Acción antes de producción |
|---|---|---|
| `AgroForm.Web/web.config` | `ASPNETCORE_DETAILEDERRORS=false` y `stdoutLogEnabled=false` | Verificar que la copia publicada conserve ambos en `false`; si se cambian, el despliegue no se considera listo. |
| `AgroForm.Web/appsettings.json` | `AllowedHosts: "*"` | Restringir al dominio real mediante `AllowedHosts` o configuración del host/reverse proxy. |
| `Script SQL/insert.sql` | Ya no inserta usuarios ni credenciales; solo catálogos | Revisar la copia y ejecutarla para la semilla de catálogos. El primer SuperAdmin se crea aparte (6.3). |
| `Script SQL/IX_indices.sql` | Idempotente: usa `IF NOT EXISTS` y no repite índices existentes | Ejecutarlo con backup y revisar que no falte ningún índice nuevo. |
| `DataProtection` | El código no configura cifrado explícito del key ring | Restringir ACL del directorio y tratar los archivos como secretos. Ver `runbook-rotacion-secretos.md`. |
| Health check | `/health` verifica SQL con `SqlConnectivityHealthCheck` (timeout 3–5 s) | No valida DataProtection ni RLS; el smoke incluye login y consulta SQL real. |

### 2.4. Artefacto y evidencia

- [ ] Build Release sin errores ni advertencias.
- [ ] Suite unitaria verde.
- [ ] Suite de integración SQL/RLS verde en un SQL Server real.
- [ ] `dotnet list package --vulnerable` sin hallazgos.
- [ ] Hash SHA-256 del artefacto registrado en el ticket.
- [ ] Aprobación de UAT y go/no-go según `uat-go-live.md`.

---

## 3. Variables de configuración

La aplicación falla al arrancar si falta `ConnectionStrings:SQL`, `ConnectionStrings:SQLSystem` o, fuera de Development, `App:PublicBaseUrl`. El resto tiene valores por defecto, pero varios deben cambiarse para producción.

| Variable | Obligatoria | Uso | Valor / observación |
|---|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | Sí | Ambiente de ASP.NET Core | `Production` |
| `ConnectionStrings__SQL` | Sí | Conexión de la aplicación con `agroform_app` | `Server=<sql-host>;Database=AgroForm;User Id=agroform_app;Password=<secreto>;Encrypt=True;TrustServerCertificate=False;Application Name=AgroForm;` |
| `ConnectionStrings__SQLSystem` | Sí | Conexión del scope de sistema con `agroform_system` | Mismo formato, `User Id=agroform_system`. Es una credencial de mayor privilegio: custodiala aparte. |
| `App__PublicBaseUrl` | Sí en producción | URL pública canónica para links de activación, registro y logo de mails | Debe ser absoluta (`https://app.tudominio.com`); el arranque falla si falta o es inválida fuera de Development. |
| `Email__ResendKey` | Si se envían mails reales | API key de Resend (contraseña SMTP `resend`) | Secreto en `appsettings` local ignorado por Git o en bóveda/variable de entorno; nunca versionado. En Development puede omitirse con `Email__OmitirEnvios=true`. |
| `Email__FromAddress` | Si se envían mails reales | Remitente verificado en Resend | Dominio con SPF/DKIM verificados; por ejemplo `no-reply@tudominio.com`. |
| `Email__FromName` | Opcional | Nombre visible del remitente | Por defecto `RindeCampo`; el `From` sale como `{FromName} Activación`. |
| `Email__ReplyTo` / `Email__ListUnsubscribe` | Opcional | Buzón de respuesta / baja | Solo si se configuró un buzón monitoreado. |
| `Email__OmitirEnvios` | Recomendada en QA/demo | Si es `true`, no abre SMTP y audita `Omitido` | En producción real debe quedar `false` o ausente. En Development `appsettings.Development.json` lo deja en `true`. |
| `DataProtection__KeysPath` | **Sí en producción** | Key ring persistente | Ruta absoluta, por ejemplo `D:\AgroForm\keys`; nunca dentro del repo, del content root ni del artefacto. Debe existir o poder crearse y ser escribible: si falta, es relativa, queda dentro de la app o no es escribible, **el arranque falla cerrado**. En Development, si se omite, usa `contentRoot/keys`. |
| `Copernicus__TileCacheRoot` | Recomendada | Caché de tiles | Ruta absoluta persistente y escribible, por ejemplo `D:\AgroForm\satelite-tiles`. Si es relativa, queda bajo el content root. |
| `Copernicus__TileCacheMaxBytes` | Opcional | Tope de bytes del caché de tiles | Default `268435456` (256 MB). Si se supera, elimina vencidos y luego los más antiguos; si el tile nuevo no cabe, se sirve sin cachear. |
| `Copernicus__TileCacheMaxFiles` | Opcional | Tope de archivos del caché de tiles | Default `50000`. Se aplica junto con `TileCacheDias` y el tope de bytes. |
| `Copernicus__ClientId` | Para satélite | Cliente OAuth de Copernicus | Secreto de configuración; no es password de usuario. |
| `Copernicus__ClientSecret` | Para satélite | Secreto OAuth de Copernicus | Bóveda/variable de entorno. |
| `Automation__ApiKey` | Para automatización global | API key de endpoints `/api/automation/*` (dólar, lluvia global, resumen) | Credencial de sistema **global**: no debe usarse en frontend ni en `/satelite/*` (ahí se usan API keys por licencia de `ApiKeysLicencia`/`/ApiKey/*`). Si está vacía, esos endpoints globales devuelven 401. Las invocaciones de lluvia se auditan con `idLicencia` sin clave ni payload. |
| `Tenancy__AppRole` | Opcional | Rol SQL esperado para el login de aplicación | Default `agroform_app_role`. La guardia de arranque y `/health` fallan si `ConnectionStrings:SQL` no pertenece a este rol o si tiene privilegios que evaden RLS. No cambiar salvo que el script RLS defina otro rol. |
| `Tenancy__SystemRole` | Opcional | Rol SQL esperado para el login de sistema | Default `agroform_system_role`. La guardia falla si `ConnectionStrings:SQLSystem` no pertenece a este rol o es igual a `SQL`. |
| `Tenancy__SkipSqlGuard` | **Sólo Development/Testing** | Omite la guardia SQL/RLS al arrancar | Debe quedar `false`/ausente en Production/Staging: allí se ignora (se registra `Critical`) y la guardia se ejecuta igual. Un bypass en Development/Testing también registra `Critical`; no usarlo en QA compartido sin justificarlo. Alias: `Tenancy__EnforceSqlGuard=false` (mismo comportamiento). |
| `OpenMeteo__BaseUrl` | Opcional | Cliente Open-Meteo (`OpenMeteoService`) | Default `https://api.open-meteo.com` (tier free no comercial, datos CC BY 4.0; la UI muestra atribución). |
| `OpenMeteo__Timezone` | Opcional | Zona horaria de lluvia diaria | Default `America/Argentina/Buenos_Aires`. |
| `Cors__AllowedOrigins__0` | Solo si hay frontend cruzado | Origen permitido | Si está vacío, el código permite solo orígenes `localhost`. Revisar antes de publicar. |
| `AllowedHosts` | Recomendada | Hosts aceptados | Restringir al dominio real. |
| `ASPNETCORE_DETAILEDERRORS` | Sí en producción | Página de error detallada | `false`. El `web.config` actual lo deja en `true` y **prevalece** sobre la variable de entorno; corregir el `web.config`. |

Notas:

- `Logging__LogLevel__Default` de `appsettings*.json` **no** cambia Serilog: el logger se configura en código con mínimo `Warning`. Ver `observabilidad.md`.
- No uses `dotnet user-secrets` en producción. Es una herramienta de Development.
- Las variables de entorno se leen al iniciar el proceso. Después de cambiarlas, hay que reciclar el app pool o reiniciar el servicio.
- No pongas secretos en `web.config` versionado. Si el hosting solo permite `web.config`, usá su mecanismo de cifrado o variables a nivel de app pool/máquina y restringí el acceso.

### 3.1. Cadenas de conexión: criterio

- `agroform_app`: login de la aplicación, miembro de `agroform_app_role`, sin ownership, sin `db_owner`, sin `sysadmin`. RLS se aplica.
- `agroform_system`: login de sistema, miembro de `agroform_system_role`. El interceptor lo usa **solo** cuando el código abre `BeginSystemScope` (login, consola de administración, jobs). No debe usarse como conexión por defecto.
- `agroform_app_role` no tiene DML a nivel schema: el script RLS concede permisos explícitos por tabla (sin DML en `EmailEnviado`, sólo `SELECT` en `Licencias`, `SELECT` en catálogos globales, `VIEW DEFINITION` sólo para metadata de la política) y `EXECUTE` sobre `dbo` para `sp_labores`. `agroform_system_role` conserva DML sobre `dbo` para los scopes de sistema. Si una verificación manual contradice esto, detené el despliegue: la guardia de arranque debe fallar cerrada.
- No agregues `MultipleActiveResultSets=True` salvo que se justifique; no es necesario para el patrón actual.
- En producción, usá `Encrypt=True` y un certificado válido. `TrustServerCertificate=True` solo como excepción documentada y con red controlada.

---

## 4. Construcción y publicación del artefacto

### 4.1. Build y tests

Desde la raíz del repositorio:

```powershell
dotnet restore AgroForm.sln
dotnet build AgroForm.sln --configuration Release --nologo
dotnet test AgroForm.Tests/AgroForm.Tests.csproj --configuration Release --no-build --nologo
```

La suite de integración necesita un SQL Server administrable. Por defecto usa LocalDB; para un SQL Server explícito:

```powershell
$env:AGROFORM_SQL_ADMIN_CONNECTION = "Server=<sql-host>;Database=master;Integrated Security=True;TrustServerCertificate=True;Encrypt=False"
dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --configuration Release --no-build --nologo
```

> La suite de integración crea una base descartable y la elimina al terminar. No la apuntes a producción.

Escaneo de dependencias:

```powershell
dotnet list AgroForm.sln package --include-transitive --vulnerable
```

Registrá en el ticket: fecha, commit, resultado de build, cantidad de tests y salida del escaneo. No adjuntes secretos.

### 4.2. Publicar

```powershell
$version = "20261209-1"
$out = ".\artifacts\agroform-$version"
dotnet publish AgroForm.Web/AgroForm.Web.csproj `
  --configuration Release `
  --output $out `
  --no-restore

Get-ChildItem $out | Select-Object Name, Length
```

Verificá que el artefacto contenga, como mínimo:

- `AgroForm.Web.dll`
- `web.config`
- `appsettings.json` y `appsettings.Production.json`
- `wwwroot/`
- Las dependencias de `AgroForm.Business`, `AgroForm.Data` y `AgroForm.Model`

Verificá que **no** contenga:

- `keys/`
- `logs/`
- `.git/`
- `appsettings.Development.json` con secretos
- Archivos de user-secrets
- `satelite-tiles/` con datos de otro ambiente

Si empaquetás el directorio:

```powershell
Compress-Archive -Path "$out\*" -DestinationPath ".\artifacts\agroform-$version.zip" -Force
```

Generá el hash **después** de crear el ZIP y guardalo en el ticket:

```powershell
Get-FileHash ".\artifacts\agroform-$version.zip" -Algorithm SHA256
```

### 4.3. Publish profiles existentes

En `AgroForm.Web/Properties/PublishProfiles/` hay perfiles locales para Web Deploy y FTP. Están ignorados por Git (`*.pubxml`) y pueden contener destinos y usuarios del entorno de prueba.

- No asumas que el destino del perfil es producción.
- Verificá el nombre del sitio, la URL y el certificado antes de publicar.
- No publiques el perfil FTP de prueba sobre producción.
- No agregues contraseñas al repositorio. Si el perfil guarda credenciales, tratalo como secreto y rotalo.

---

## 5. Preparación de SQL Server

### 5.1. Verificar versión, edición y permisos

Con una cuenta administradora:

```sql
SELECT @@VERSION AS Version;
SELECT SERVERPROPERTY('Edition') AS Edicion,
       SERVERPROPERTY('ProductMajorVersion') AS VersionMayor;
SELECT IS_SRVROLEMEMBER('sysadmin') AS EsSysadmin;
```

Comprobá que la edición soporte RLS. Si no, detené el despliegue: el esquema no es compatible.

### 5.2. Confirmar que la base es nueva

```sql
SELECT DB_ID(N'AgroForm') AS ExisteBaseAgroForm;
```

- `NULL`: base nueva; creá una base **vacía** `AgroForm` y después ejecutá `base_datos.sql`. El script empieza con `ALTER DATABASE`/`DROP DATABASE`, así que falla si la base no existe antes de llegar al `CREATE DATABASE`.
- Distinto de `NULL`: **no ejecutes** `base_datos.sql`. Hacé backup y definí un plan de migración. El script hace `DROP DATABASE` y pierde todos los datos.

Para el caso de base nueva, crear la base vacía:

```sql
USE master;
GO
CREATE DATABASE [AgroForm];
GO
```

Después `base_datos.sql` la pone en `SINGLE_USER`, la elimina y la vuelve a crear. Si el script falla a mitad de camino, la base puede quedar en `SINGLE_USER`; para recuperar el acceso:

```sql
ALTER DATABASE [AgroForm] SET MULTI_USER;
```

### 5.3. Orden de scripts

Para una base nueva, el orden recomendado es:

1. `Script SQL/base_datos.sql` - crea la base y el esquema (incluye `TokensUsuario`, `EmailEnviado` y `Licencias.NombreContacto NVARCHAR(150)`).
2. `Script SQL/sp_labores.sql` - crea el procedimiento `GetLaboresByAsync`, usado por la pantalla de labores. Es idempotente (`CREATE OR ALTER`).
3. `Script SQL/fks_compuestas.sql` - agrega claves alternas y FKs `(Id, IdLicencia)`. Es idempotente.
4. Semilla de catálogos (opcional pero necesaria para operar): `insert.sql` revisado, que ya no contiene usuarios. Ver 6.2.
5. `Script SQL/IX_indices.sql` - crea los índices de forma idempotente (incluye índices de tokens y auditoría de mails).
6. `Script SQL/rls_multitenancy.sql` - crea logins/roles, backfill y política RLS (todas las tablas de tenancy + globales sensibles `Licencias` y `EmailEnviado`; `TokensUsuario` en FILTER/BLOCK). Ejecutar con cuenta administradora y `sqlcmd -I` (ver 5.5 y 5.8).
7. Bootstrap del primer SuperAdmin. Ver 6.3.

Para una base existente (actualización incremental): hacer backup, ejecutar en orden `Script SQL/migracion_2026_12.sql` (crea `TokensUsuario`/`EmailEnviado` si faltan, hace el backfill único de `Usuarios.EmailConfirmed` al crear `TokensUsuario`, amplía `Licencias.NombreContacto` a `NVARCHAR(150)` y aplica los demás cambios incrementales; es idempotente) y `Script SQL/migracion_2027_04.sql` (Fase 2: tablas/columnas de WhatsApp/alertas/órdenes de trabajo/documentos/importaciones/cartera/auditoría, más `MarcasClienteAsesor` y `AdjuntosOrdenTrabajo`; idempotente), luego `Script SQL/IX_indices.sql`, `Script SQL/fks_compuestas.sql`, `Script SQL/sp_labores.sql` y por último `Script SQL/rls_multitenancy.sql` con cuenta administradora. Si la base ya tiene aplicada una migración previa, no hace falta re-ejecutarla, pero `migracion_2027_04.sql` debe ejecutarse antes de `IX_indices.sql`/`fks_compuestas.sql`/`rls_multitenancy.sql` porque crea las tablas de Fase 2 y sin ellas la política RLS falla. No re-ejecutar `base_datos.sql` sobre una base existente.

> `sp_labores.sql` no está incluido en `base_datos.sql` y no declara `USE AgroForm`; por eso el comando de abajo usa `-d AgroForm`. Si se omite, las pantallas que ejecutan `GetLaboresByAsync` fallan. Verificalo en el smoke.

### 5.4. Ejecutar base, procedimiento y FKs

```powershell
$server = "<sql-host>"

sqlcmd -S $server -E -b -f 65001 -i ".\Script SQL\base_datos.sql"
sqlcmd -S $server -E -b -f 65001 -d AgroForm -i ".\Script SQL\sp_labores.sql"
sqlcmd -S $server -E -b -f 65001 -i ".\Script SQL\fks_compuestas.sql"
```

Si usás autenticación SQL para la cuenta administradora, evitá dejar la contraseña en el historial:

```powershell
sqlcmd -S $server -U <admin-user> -P
```

`sqlcmd` pide la contraseña de forma interactiva si se omite el valor de `-P`.

Verificá que `base_datos.sql` haya terminado sin errores. El script tiene `DROP DATABASE`; un error a mitad de camino puede dejar la base en estado inconsistente. Si falla, no sigas: revisá el mensaje y recreá la base desde cero.

### 5.5. Preparar y ejecutar RLS con contraseñas reales

`rls_multitenancy.sql` trae dos contraseñas de ejemplo:

- `CAMBIAR_ESTA_CLAVE_ANTES_DE_EJECUTAR` para `agroform_app`
- `CAMBIAR_ESTA_CLAVE_SYSTEM_ANTES_DE_EJECUTAR` para `agroform_system`

No las ejecutes tal cual. Generá contraseñas fuertes (32+ caracteres, mayúsculas, minúsculas, números y símbolos) y reemplazalas en una **copia temporal** del script. No modifiques el archivo del repositorio.

```powershell
$appSecure = Read-Host "Password para agroform_app" -AsSecureString
$sysSecure = Read-Host "Password para agroform_system" -AsSecureString
$appPwd = [System.Net.NetworkCredential]::new('', $appSecure).Password
$sysPwd = [System.Net.NetworkCredential]::new('', $sysSecure).Password

$template = Get-Content -LiteralPath ".\Script SQL\rls_multitenancy.sql" -Raw
$script = $template.Replace('CAMBIAR_ESTA_CLAVE_ANTES_DE_EJECUTAR', $appPwd)
$script = $script.Replace('CAMBIAR_ESTA_CLAVE_SYSTEM_ANTES_DE_EJECUTAR', $sysPwd)

$tmp = Join-Path $env:TEMP ("agroform-rls-{0}.sql" -f (Get-Date -Format 'yyyyMMddHHmmss'))
Set-Content -LiteralPath $tmp -Value $script -Encoding UTF8

sqlcmd -S $server -E -b -f 65001 -I -i $tmp

Remove-Item -LiteralPath $tmp -Force
Remove-Variable appPwd, sysPwd, appSecure, sysSecure
```

Buenas prácticas:

- El archivo temporal contiene contraseñas en claro. Restringí su ACL o usá un directorio temporal privado; borralo apenas termine.
- No ejecutes este bloque en una terminal grabada ni en un pipeline que imprima el contenido.
- Si el script falla, borrá el temporal y revisá el error antes de reintentar.
- Si usás SSMS, podés reemplazar manualmente las dos cadenas y ejecutar; no guardes la copia modificada.

El script hace `USE AgroForm`. Si la base se llama distinto, adaptá una copia; no cambies el nombre en producción sin revisar todas las referencias.

> Si el login ya existe, el script **no** cambia su contraseña: solo lo crea cuando falta. Para rotar una credencial existente, seguí `runbook-rotacion-secretos.md`; no reejecutes el script esperando que actualice el password.

> El script elimina y recrea `TenantPolicy` (`DROP SECURITY POLICY` + `CREATE SECURITY POLICY`). No lo ejecutes con tráfico activo: durante esa ventana la base queda sin la capa RLS. Hacelo en mantenimiento, con backup y verificando la política al final.

### 5.6. Verificación posterior a RLS

Ejecutá con una cuenta administradora:

```sql
USE AgroForm;
GO

SELECT name, is_disabled, is_policy_checked, is_expiration_checked
FROM sys.sql_logins
WHERE name IN (N'agroform_app', N'agroform_system');

SELECT
    IS_ROLEMEMBER(N'db_owner', N'agroform_app') AS AppEsDbOwner,          -- esperado 0
    IS_ROLEMEMBER(N'agroform_app_role', N'agroform_app') AS AppTieneRol,  -- esperado 1
    IS_ROLEMEMBER(N'agroform_system_role', N'agroform_system') AS SystemTieneRol; -- esperado 1

SELECT name, is_enabled
FROM sys.security_policies;
```

Verificá que ningún login de aplicación esté en `sysadmin`:

```sql
SELECT p.name
FROM sys.server_role_members rm
JOIN sys.server_principals r ON r.principal_id = rm.role_principal_id
JOIN sys.server_principals p ON p.principal_id = rm.member_principal_id
WHERE r.name = N'sysadmin'
  AND p.name IN (N'agroform_app', N'agroform_system');
-- Esperado: 0 filas
```

Si `is_policy_checked = 0`, evaluá aplicar política de contraseñas después de confirmar que la clave cumple los requisitos:

```sql
ALTER LOGIN agroform_app WITH CHECK_POLICY = ON, CHECK_EXPIRATION = OFF;
ALTER LOGIN agroform_system WITH CHECK_POLICY = ON, CHECK_EXPIRATION = OFF;
```

`CHECK_EXPIRATION = OFF` es habitual en cuentas de servicio para evitar una caída por vencimiento; la decisión debe quedar registrada. Si la organización exige expiración, coordiná la rotación antes del vencimiento.

### 5.7. Verificación rápida de RLS

Necesitás al menos dos licencias con datos para que la prueba sea significativa. Como `agroform_app`:

```sql
EXEC sys.sp_set_session_context @key = N'IdLicencia', @value = 1, @read_only = 0;
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 0, @read_only = 0;
SELECT COUNT(*) AS CamposLicencia1 FROM dbo.Campos;

EXEC sys.sp_set_session_context @key = N'IdLicencia', @value = NULL, @read_only = 0;
SELECT COUNT(*) AS SinContexto FROM dbo.Campos; -- esperado 0

EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;
SELECT COUNT(*) AS Todo FROM dbo.Campos; -- esperado todas; solo funciona con rol de sistema
```

La última prueba debe ejecutarse con `agroform_system`, no con `agroform_app`: el login de aplicación no debe poder saltar RLS solo seteando `EsSistema`.

> RLS bloquea `DELETE` cross-tenant con predicados `BEFORE DELETE` en las tablas de tenant, además del FILTER de lectura y del write guard de la aplicación. `TRUNCATE TABLE` no pasa por el predicado: no des acceso SQL crudo a usuarios ni jobs no confiables. Ver `Script SQL/rls_multitenancy.sql`, notas operativas.

### 5.8. Orden de despliegue del endurecimiento RLS (25/12/2026)

Aplica al actualizar una base existente con el `rls_multitenancy.sql` nuevo (RLS sobre
`Licencias`/`EmailEnviado`, `GRANT VIEW DEFINITION` para metadata y guardia runtime). La
aplicación nueva es compatible con la política vieja **sólo si** la guardia puede
comprobar la política: con el script anterior y `dbo.Campos` vacía, el arranque en
Production/Staging falla cerrado (`TENANT_POLICY_DISABLED`); es el comportamiento
esperado, no un bypass.

1. **Backup previo** de la base (`runbook-backup-restore.md`). No ejecutar nunca
   `base_datos.sql` sobre una base existente.
2. **Desplegar la aplicación compatible** con política vieja/nueva. En producción el
   arranque correrá la guardia: si falla por política vieja sin datos, aplicar el paso 3
   de inmediato en la misma ventana o mantener el bypass sólo en Development/Testing,
   nunca en Production/Staging.
3. **Aplicar `Script SQL/rls_multitenancy.sql` actualizado** con cuenta administradora y
   `sqlcmd -I` (ver 5.5), en ventana de mantenimiento (el script recrea `TenantPolicy`).
4. **Verificar `/health` y la guardia**: `GET /health` debe devolver `Healthy` (incluye
   `sql` y `sql-tenant-isolation`). Confirmar en logs que no hay `Validación de
   aislamiento SQL/RLS falló: <Código>`; revisar que `agroform_app` no sea `db_owner`,
   `sysadmin`, owner de la base ni miembro de `agroform_system_role`, y que
   `ConnectionStrings:SQLSystem` sea distinta y del rol de sistema.
5. **Probar login normal y SuperAdmin** (simulación de licencia y consola admin). Verificar
   que un usuario de licencia no ve datos de otra y que `/health` sigue Healthy.
6. **Rollback:** restaurar el backup (sección 10.3/10.4) o volver a la versión anterior
   del script si sólo se revierte RLS; no revertir a medias con tráfico activo.

Si la guardia falla, los códigos esperados son `APP_ROLE_MISSING`, `APP_DB_OWNER`,
`APP_SYSTEM_ROLE`, `APP_DATABASE_OWNER`, `APP_SYSADMIN`, `TENANT_POLICY_MISSING`,
`TENANT_POLICY_DISABLED`, `SYSTEM_ROLE_MISSING`, `SYSTEM_SAME_AS_APP`, `SQL_NOT_CONFIGURED`,
`SQLSYSTEM_NOT_CONFIGURED` o `TIMEOUT`; los mensajes no exponen credenciales.

---

## 6. Datos iniciales

### 6.1. Qué datos mínimos necesita la aplicación

Para operar hacen falta, como mínimo:

- Al menos una `Licencia` activa.
- Un `SuperAdmin` para la consola de administración.
- Monedas, tipos de actividad, cultivos, estados fenológicos, catálogos y unidades de medida.
- Una campaña y un campo/lote de prueba para el smoke.

`base_datos.sql` crea el esquema, pero **no** inserta datos.

### 6.2. Semilla de catálogos

`Script SQL/insert.sql` ya **no** crea usuarios ni credenciales. Contiene únicamente:

- Monedas, tipos de actividad, cultivos, estados fenológicos, catálogos, unidades de medida y relaciones.

Procedimiento propuesto:

1. Revisar `insert.sql` y ejecutarlo para la semilla de catálogos.
2. Ejecutarlo **antes** de aplicar RLS (recomendado), o después con `EsSistema = 1` y una cuenta con rol de sistema.
3. Verificar los conteos.
4. Crear el primer SuperAdmin con el procedimiento de 6.3; no agregues usuarios demo al script.

Si se ejecuta antes de RLS:

```powershell
sqlcmd -S $server -E -b -f 65001 -d AgroForm -i ".\<ruta-segura>\seed-catalogos.sql"
```

Si se ejecuta después de RLS, la sesión debe declarar contexto de sistema:

```sql
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;
```

Verificación:

```sql
USE AgroForm;
SELECT 'Monedas' AS Tabla, COUNT(*) AS Filas FROM dbo.Monedas
UNION ALL SELECT 'TiposActividad', COUNT(*) FROM dbo.TiposActividad
UNION ALL SELECT 'Cultivos', COUNT(*) FROM dbo.Cultivos
UNION ALL SELECT 'EstadosFenologicos', COUNT(*) FROM dbo.EstadosFenologicos
UNION ALL SELECT 'Catalogos', COUNT(*) FROM dbo.Catalogos
UNION ALL SELECT 'UnidadesMedida', COUNT(*) FROM dbo.UnidadesMedida;
```

Los catálogos globales deben tener `IdLicencia NULL`; los propios, la licencia correspondiente.

### 6.3. Bootstrap del primer SuperAdmin

El código usa `PasswordHasher<Usuario>` de ASP.NET Identity (PBKDF2) y conserva compatibilidad con el formato legacy HMAC-SHA512. No hay un flujo de "primer arranque" ni un CLI de bootstrap en el repositorio.

`insert.sql` ya no incluye un hash demo; el primer SuperAdmin debe crearse con este procedimiento, nunca con una credencial versionada.

Procedimiento propuesto, pendiente de validar en staging:

1. Desarrollo genera el hash con el mismo método de la aplicación (`UsuarioService.HashPassword`) en un proceso controlado y lo entrega por un canal seguro. No generar el hash con herramientas externas que no repliquen el formato exacto.
2. El DBA inserta el usuario en un contexto de sistema:

```sql
USE AgroForm;
GO
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;

INSERT INTO dbo.Usuarios
    (IdLicencia, Nombre, Email, Rol, Activo, PasswordHash, PasswordSalt,
     EmailConfirmed, SuperAdmin, RegistrationDate, RegistrationUser)
VALUES
    (NULL, N'SuperAdmin inicial', N'<email>', 2, 1, N'<hash-generado>', 0x,
     1, 1, GETDATE(), N'bootstrap');
```

`Rol = 2` corresponde a `SuperAdmin` en el enum actual. `PasswordSalt = 0x` es un arreglo vacío; el verificador nuevo usa el hash PBKDF2.

3. Verificar login con el usuario creado.
4. Cambiar la contraseña inicial por el canal que defina el producto. Si no existe un flujo de cambio, registralo como pendiente antes de habilitar usuarios reales.

**Gate:** si no hay una forma controlada de generar el hash, el go-live no debe usar un usuario demo. Es un bloqueante de bootstrap, no una tarea de DBA improvisada.

### 6.4. Crear licencia y administrador de licencia

Una vez que el SuperAdmin puede entrar:

1. Ingresar a `/Administrador`.
2. Crear la licencia y su administrador desde la consola, o usar el flujo de `Licencia/CreateWithAdmin` si la UI lo expone.
3. Verificar que el administrador de licencia pueda iniciar sesión y que no vea datos de otra licencia.
4. Crear campaña, campo y lote de prueba.

No insertes `IdLicencia`, `IdCampania`, `IdUsuario` ni `IdRol` desde el cliente en flujos normales: salen del contexto/claims.

---

## 7. Despliegue de la aplicación

### 7.1. Layout recomendado

```text
C:\Sites\AgroForm\
  current\                 <- artefacto publicado
  releases\
    20261209-1\
  keys\                    <- DataProtection (fuera de current)
  satelite-tiles\          <- caché (fuera de current)
  logs\                    <- logs de la app (ver nota)
```

Notas:

- `logs/` se escribe bajo el content root de la aplicación (`logs/logfile*.txt`). Si reemplazás la carpeta `current`, perdés los logs. Opciones: desplegar en un directorio estable, usar un junction `current\logs` a un volumen persistente, o recolectar los logs antes de reemplazar. Ver `observabilidad.md`.
- `keys/` y `satelite-tiles/` deben quedar fuera del artefacto y sobrevivir a los despliegues.
- No des permiso de escritura sobre los binarios; solo sobre `keys`, `logs` y `satelite-tiles`.

### 7.2. IIS (Windows)

1. Instalar **ASP.NET Core Hosting Bundle 10** en el servidor. Verificar:

   ```powershell
   dotnet --list-runtimes
   ```

2. Crear un application pool:
   - .NET CLR version: **No Managed Code**.
   - Identidad: `ApplicationPoolIdentity` o una cuenta de servicio dedicada.
   - `Start Mode`: `AlwaysRunning` (recomendado).
   - `Idle Time-out`: `0` (recomendado para producción).

3. Crear el sitio con binding HTTPS y certificado válido.
4. Copiar el artefacto a `current` (o a `releases\<version>` y apuntar el sitio).
5. Configurar las variables de entorno a nivel de app pool/máquina/servicio. Ejemplo ilustrativo en PowerShell (no ejecutar con valores reales en una terminal compartida):

   ```powershell
   [Environment]::SetEnvironmentVariable('ASPNETCORE_ENVIRONMENT', 'Production', 'Machine')
   [Environment]::SetEnvironmentVariable('ConnectionStrings__SQL', '<cadena-app>', 'Machine')
   [Environment]::SetEnvironmentVariable('ConnectionStrings__SQLSystem', '<cadena-system>', 'Machine')
   [Environment]::SetEnvironmentVariable('App__PublicBaseUrl', 'https://app.tudominio.com', 'Machine')
   [Environment]::SetEnvironmentVariable('Email__ResendKey', '<clave-resend>', 'Machine')
   [Environment]::SetEnvironmentVariable('Email__FromAddress', 'no-reply@tudominio.com', 'Machine')
   [Environment]::SetEnvironmentVariable('DataProtection__KeysPath', 'D:\AgroForm\keys', 'Machine')
   [Environment]::SetEnvironmentVariable('Copernicus__TileCacheRoot', 'D:\AgroForm\satelite-tiles', 'Machine')
   ```

   Requiere una consola elevada. Las variables a nivel máquina quedan en el registro y son visibles para administradores. Si la organización tiene un vault o un mecanismo de secretos del host, usalo. Después de cambiarlas, reciclá el app pool.

6. Verificar `web.config`:
   - `ASPNETCORE_ENVIRONMENT=Production`.
   - `ASPNETCORE_DETAILEDERRORS=false`.
   - `stdoutLogEnabled=false` (o controlado y con retención).
   - `hostingModel="inprocess"` es el modo actual; si el hosting no lo soporta, evaluar `outofprocess` y probar.
7. Permisos NTFS:
   - Lectura/ejecución sobre `current`.
   - Modificación sobre `keys`, `logs` y `satelite-tiles`.
   - Sin escritura sobre binarios ni `web.config`.
8. Iniciar el sitio y revisar el Event Viewer/Logs de IIS si no arranca.

### 7.3. Kestrel/systemd (Linux, opcional)

Si el destino es Linux, la aplicación puede correr con Kestrel detrás de un reverse proxy. Ejemplo de unidad:

```ini
[Unit]
Description=AgroForm
After=network.target

[Service]
WorkingDirectory=/opt/agroform/current
ExecStart=/usr/bin/dotnet /opt/agroform/current/AgroForm.Web.dll
Restart=always
RestartSec=10
Environment=ASPNETCORE_ENVIRONMENT=Production
EnvironmentFile=/etc/agroform/agroform.env
User=agroform
Group=agroform

[Install]
WantedBy=multi-user.target
```

- El archivo `/etc/agroform/agroform.env` debe tener permisos `600` y pertenecer a la cuenta del servicio.
- El reverse proxy debe enviar `X-Forwarded-Proto` y `X-Forwarded-For`. La aplicación configura `ForwardedHeaders` y, por defecto, solo confía en loopback; si el proxy está en otra IP, agregala en `ForwardedHeaders:KnownProxies`. Sin esa configuración, la redirección HTTPS puede entrar en loop o registrar IPs incorrectas.
- El proxy debe permitir cuerpos grandes solo si se usan cargas de geometrías; no lo abras sin necesidad.

### 7.4. DataProtection

- Crear el directorio `DataProtection__KeysPath` antes de iniciar.
- Otorgar Modificación a la cuenta de la aplicación.
- No copiar el key ring al repositorio ni al artefacto.
- En la primera ejecución se genera una clave. Hacé backup del directorio según `runbook-backup-restore.md`.
- Si hay más de una instancia, todas deben usar el mismo key ring y el mismo `SetApplicationName("AgroForm")`. La sesión sigue siendo en memoria: usá sticky sessions o cambiá a un almacén distribuido.
- La ruta debe ser absoluta, estar fuera del directorio de la aplicación y ser escribible por el proceso. Si falta, no es absoluta, queda dentro del content root o no se puede escribir, **el arranque en producción falla** (`DataProtectionKeyRingPolicy`); no se usan claves efímeras silenciosamente.
- Se aplican headers de seguridad (`X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, `Permissions-Policy`, COOP y CSP en `Report-Only`); HTML/manifest/service worker/SEO se sirven con `no-cache` para no quedar fijados un año en caché.

### 7.5. Arranque y primeras señales

```powershell
$baseUrl = "https://<host>"
$health = Invoke-WebRequest "$baseUrl/health" -UseBasicParsing
$health.StatusCode
$health.Content
```

Esperado: HTTP 200 y JSON con `status: "Healthy"`. Verifica conectividad SQL, pero no DataProtection ni RLS.

Revisá los logs:

```powershell
Get-ChildItem ".\logs\logfile*.txt" -ErrorAction SilentlyContinue |
  Sort-Object LastWriteTime -Descending |
  Select-Object -First 3 Name, LastWriteTime, Length

Select-String -Path ".\logs\logfile*.txt" -Pattern "Fatal|Error|Exception" |
  Select-Object -Last 50
```

> El arranque emite un evento informativo `- Environment: Production`. No es un error; si ves `Fatal`/`Error`, revisá el stack y el contexto.

---

## 8. Smoke test posterior al despliegue

Ejecutar en orden. Si un paso falla, detenerse y evaluar rollback.

| # | Prueba | Cómo | Esperado |
|---|---|---|---|
| 1 | Liveness | `GET /health` | 200, `status: Healthy` |
| 2 | Página de login | Abrir `https://<host>/Access/Login` | 200, formulario visible, HTTPS y cookie `Secure` |
| 3 | Login SuperAdmin | Ingresar con el usuario bootstrap | Redirección a `/Administrador`; sin error 500 |
| 4 | Consola admin | Listar licencias | Datos visibles, sin excepción |
| 5 | Simulación de licencia | Simular una licencia | Banner de simulación; datos de esa licencia |
| 6 | Login de licencia | Usuario administrador de la licencia | Redirección a `/Home`; menú según rol |
| 7 | Aislamiento visual | Con usuario A, intentar abrir un ID de B por URL | 404/403; no se muestran datos de B |
| 8 | Labores | Abrir `/Actividad/Index` y `/Campo/Index` | Cargan listados; no falla el SP `GetLaboresByAsync` |
| 9 | Campaña | Abrir `/Campania/Index` y seleccionar campaña | Cambia el contexto; no se mezclan datos |
| 10 | SQL directo RLS | Como `agroform_app`, setear `IdLicencia=1` y contar `Campos` | Solo filas de la licencia 1 |
| 11 | SQL sin contexto | Setear `IdLicencia=NULL` y contar | 0 filas |
| 12 | SQL sistema | Como `agroform_system`, `EsSistema=1` y contar | Todas las filas permitidas |
| 13 | API key | `POST /api/automation/dolar/actualizar` con header `x-api-key` | 200 si la key es válida; 401 si es inválida |
| 14 | API key ausente | Mismo endpoint sin header | 401 |
| 14b | Lluvia automática (n8n) | `POST /api/automation/lluvia/consultar` con `x-api-key` (sin parámetros procesa ayer; opcional `fecha=YYYY-MM-DD` o `desde`/`hasta` máx. 92 días e `idLicencia`) | 200 con `{ ok, success, data: resumen }` (creados/actualizados/omitidos/errores/notificaciones); 401 con key inválida/ausente; 400 por fecha inválida o fuera de rango. Programar cron diario (p. ej. 07:00 ART) en n8n; backfill con `notificar=false` por defecto. |
| 15 | Satélite health | `GET /satelite/health` | HTTP 200; revisar `status` del JSON |
| 16 | Tile satelital | `GET /satelite/tiles/{z}/{x}/{y}.png?indice=NDVI&fecha=<fecha>` autenticado | Imagen o error controlado; sin stack trace |
| 17 | 404 | Abrir una ruta inexistente | Página 404, sin stack trace |
| 18 | Logs | Buscar `Fatal`, `Exception` o `TenantViolation` | Sin errores inesperados; los esperados están justificados |
| 19 | Backups | Verificar último full/diff/log | Recientes y `RESTORE VERIFYONLY` OK |
| 20 | Alertas | Enviar una prueba al canal de guardia | Notificación recibida |

Comandos de apoyo:

```powershell
# Health
Invoke-RestMethod "https://<host>/health" | ConvertTo-Json

# Satélite: revisar el cuerpo, no solo el status HTTP
$sat = Invoke-RestMethod "https://<host>/satelite/health"
$sat | ConvertTo-Json

# API key (no imprimir la key)
Invoke-RestMethod -Method Post `
  -Uri "https://<host>/api/automation/dolar/actualizar" `
  -Headers @{ "x-api-key" = $env:AUTOMATION_API_KEY }
```

> El endpoint de dólar llama a un servicio externo y actualiza monedas. Usalo en staging o en una ventana acordada; no lo dispares a ciegas en producción.

> Lluvia automática: si se configura el cron de n8n, ejecutar primero `POST /api/automation/lluvia/consultar?idLicencia=<id>` en staging, revisar el resumen y los avisos en el modal de la campana, y confirmar que la página de Clima muestra el origen `Automático` y la atribución Open-Meteo (CC BY 4.0). El tier gratuito de Open-Meteo es para uso no comercial; antes de comercializar migrar a plan pago con `OpenMeteo__ApiKey` o cambiar de proveedor.

### 8.1. Evidencia del smoke

Guardar en el ticket:

- Captura o salida de `/health` y `/satelite/health`.
- Usuario y fecha/hora de login (sin contraseña).
- Resultado de las consultas RLS (sin datos personales).
- Salida de `RESTORE VERIFYONLY`.
- Hash del artefacto y commit.
- Cualquier warning/error con su interpretación.

---

## 9. Secuencia de cutover

### T-7 días

- [ ] Congelar alcance y esquema.
- [ ] Desplegar en staging con configuración de producción.
- [ ] Ejecutar UAT y backup/restore de ensayo.
- [ ] Rotar secretos que estén por vencer.
- [ ] Confirmar contactos y ventana.

### T-1 día

- [ ] Backup full `COPY_ONLY` de la base actual (si existe).
- [ ] Verificar restore del backup en un ambiente aislado.
- [ ] Confirmar que el artefacto es el aprobado (hash/commit).
- [ ] Confirmar que las alertas y el monitoreo están activos.
- [ ] Avisar a usuarios y soporte.

### T-0 (ventana)

1. Activar modo mantenimiento o detener el tráfico.
2. Detener la aplicación.
3. Tomar backup final (full o tail-log según corresponda).
4. Aplicar scripts de esquema, si hay.
5. Publicar el artefacto.
6. Configurar variables y permisos.
7. Iniciar la aplicación.
8. Ejecutar smoke (sección 8).
9. Abrir tráfico gradualmente.
10. Confirmar que los logs y las métricas están limpios.

### T+1 hora / T+1 día

- [ ] Revisar 5xx, latencia, logins y errores de SQL.
- [ ] Verificar que el backup posterior al cambio se ejecutó.
- [ ] Revisar espacio en disco y crecimiento de logs.
- [ ] Confirmar con soporte que no hay tickets críticos.
- [ ] Cerrar el cambio con evidencia.

---

## 10. Rollback

### 10.1. Cuándo hacer rollback

Triggers sugeridos:

- 5xx sostenido por encima del umbral acordado (por ejemplo, >5% durante 10 minutos).
- Login imposible para todos los usuarios o para una licencia completa.
- Evidencia de fuga entre licencias o de corrupción de datos.
- Error crítico de esquema o de arranque que no se resuelve en la ventana.
- Migración de datos que dejó datos inconsistentes.

No hagas rollback por un warning aislado o por un error de un usuario; primero diagnosticá con `observabilidad.md`.

### 10.2. Rollback solo de aplicación

1. Detener el app pool/servicio.
2. Cambiar el sitio a la release anterior (o restaurar la carpeta anterior).
3. Restaurar el `web.config` anterior si cambió.
4. Iniciar.
5. Verificar `/health`, login y una pantalla crítica.
6. Revisar logs.

Si el esquema cambió de forma incompatible, este rollback puede fallar. En ese caso, ir a 10.3.

### 10.3. Rollback de base de datos

> Este procedimiento pierde los datos creados después del backup. Requiere aprobación del Product Owner y del Release Manager. El detalle está en [runbook-backup-restore.md](runbook-backup-restore.md).

1. Detener la aplicación.
2. Tomar tail-log si la base está accesible y el recovery model lo permite.
3. Restaurar full + diferencial + logs hasta el punto anterior al cambio, en una base nueva o en la misma con `REPLACE`.
4. Ejecutar `DBCC CHECKDB` y verificar RLS/FKs.
5. Iniciar la versión anterior de la aplicación.
6. Smoke y comunicación.

### 10.4. Rollback de RLS

Solo si la política RLS es la causa del incidente. El script documenta:

```sql
DROP SECURITY POLICY dbo.TenantPolicy;
DROP FUNCTION dbo.fn_TenantStrictPredicate;
DROP FUNCTION dbo.fn_TenantOptionalPredicate;
DROP FUNCTION dbo.fn_TenantWritePredicate;
```

Los logins y grants pueden quedar; no afectan el esquema. Después del rollback, la aplicación sigue protegida por query filters y write guard, pero se pierde la segunda capa. Registralo como riesgo y restaurá RLS cuanto antes.

### 10.5. Rollback de secretos

- Revertir la variable de entorno a la credencial anterior y reiniciar.
- Mantener la credencial anterior habilitada durante la ventana de gracia.
- Si la credencial anterior se deshabilitó, reactivarla solo si el incidente lo justifica y con aprobación de Seguridad.
- Ver `runbook-rotacion-secretos.md`.

### 10.6. Verificación post-rollback

- [ ] `/health` 200.
- [ ] Login de SuperAdmin y de una licencia.
- [ ] Consulta SQL con `agroform_app` y contexto correcto.
- [ ] RLS habilitada o riesgo aceptado por escrito.
- [ ] Logs sin errores nuevos.
- [ ] Backup del estado actual tomado antes de cualquier otra intervención.
- [ ] Comunicación a usuarios y soporte.

---

## 11. Roles y contactos operativos

| Rol | Responsabilidad en el despliegue | Titular | Suplente | Contacto |
|---|---|---|---|---|
| Release Manager | Autoriza, coordina y decide rollback | `[completar]` | `[completar]` | `[completar]` |
| DBA | Scripts, backups, restore, logins/RLS | `[completar]` | `[completar]` | `[completar]` |
| Infraestructura / SRE | Host, IIS/Kestrel, TLS, disco, red | `[completar]` | `[completar]` | `[completar]` |
| Seguridad | Secretos, evidencia, incidente | `[completar]` | `[completar]` | `[completar]` |
| Product Owner | Aceptación funcional y comunicación | `[completar]` | `[completar]` | `[completar]` |
| Desarrollo on-call | Diagnóstico y fix forward | `[completar]` | `[completar]` | `[completar]` |

Escalamiento propuesto:

- **P1 (caído / fuga de datos):** Release Manager + DBA + Seguridad en 15 minutos.
- **P2 (degradado):** on-call + DBA en 30 minutos.
- **P3 (cosmético):** ticket al día siguiente.

---

## 12. Checklist final de despliegue

- [ ] Ticket con versión, commit, hash y ventana.
- [ ] Build/tests/escaneo de dependencias adjuntos.
- [ ] Backup inicial verificado (si aplica).
- [ ] Scripts ejecutados en orden y sin errores.
- [ ] RLS habilitada y verificada.
- [ ] FKs compuestas creadas.
- [ ] `sp_labores.sql` aplicado.
- [ ] Primer SuperAdmin creado por el procedimiento aprobado.
- [ ] Licencia, campaña, campo y lote de prueba creados.
- [ ] Variables de entorno configuradas y verificadas.
- [ ] DataProtection persistente y con backup.
- [ ] `web.config` sin detailed errors ni stdout log abierto.
- [ ] Publicación sin `keys/`, `logs/` ni secretos.
- [ ] Smoke completo.
- [ ] Monitoreo y alertas activos.
- [ ] Rollback ensayado o al menos documentado y aprobado.
- [ ] UAT y go/no-go firmados.
- [ ] Comunicación de cierre enviada.

---

## 13. Registro del despliegue

| Campo | Valor |
|---|---|
| Fecha/hora de inicio | |
| Fecha/hora de fin | |
| Versión/commit | |
| Hash del artefacto | |
| Scripts ejecutados | |
| Resultado del smoke | |
| Incidentes | |
| Rollback (sí/no) | |
| Aprobado por | |
| Observaciones | |
