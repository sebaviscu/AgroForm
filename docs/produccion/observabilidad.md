# Observabilidad y auditoría — AgroForm

- **Objetivo:** detectar fallas, diagnosticar incidentes y dejar evidencia de las acciones sensibles, con el estado real del código actual y las brechas que deben cerrarse antes o después del go-live.
- **Audiencia:** Infraestructura/SRE, DBA, Desarrollo on-call, Seguridad y Release Manager.
- **Documentos relacionados:** [Despliegue](runbook-despliegue.md), [Backup y restore](runbook-backup-restore.md), [Rotación de secretos](runbook-rotacion-secretos.md), [UAT y go-live](uat-go-live.md).

> **Importante:** varias capacidades de observabilidad todavía **no están implementadas**. Este documento separa explícitamente lo verificado en código de lo propuesto. No uses `/health` como prueba de base de datos ni asumas que hay trazas o métricas de aplicación.

---

## 1. Estado actual (verificado en código)

| Capacidad | Estado | Detalle |
|---|---|---|
| Logging de aplicación | Implementado | Serilog con sink de archivo y consola. |
| Nivel mínimo | `Warning` (con overrides `Information` acotados) | La configuración se hace en `Program.cs`, no en `appsettings`. Los `LogInformation` de `TenantSessionContextInterceptor` y `ApiKeyService` (sólo prefijo/IdLicencia, sin clave) se persisten. |
| Archivo de log | `logs/logfile.txt` | Rolling mensual (`RollingInterval.Month`), retención de 3 archivos, mínimo `Warning`. |
| Filtro | Excluye `UnauthorizedAccessException` | No se registran esas excepciones en el archivo. |
| Enriquecimiento | `FromLogContext` | No hay enrichment global de usuario, licencia, endpoint, request ID ni duración. |
| Request logging | **No implementado** | No hay `UseSerilogRequestLogging`; no hay log automático de método, ruta, status y duración. |
| Correlación | **Parcial** | `ErrorViewModel.RequestId` existe para la página de error; no se propaga a todos los logs. |
| Health de aplicación | **Implementado (básico)** | `GET /health` usa `SqlConnectivityHealthCheck` (conexión SQL directa con timeout acotado de 3 s y sin reintentos de EF); no valida DataProtection ni RLS. |
| Health satelital | Implementado | `GET /satelite/health` llama a Copernicus y devuelve HTTP 200 con `status: healthy/unhealthy`. |
| Readiness de SQL | **Implementado (básico)** | `SqlConnectivityHealthCheck` abre una conexión SQL directa y ejecuta `SELECT 1`; verifica conectividad, no permisos ni RLS. |
| Métricas de aplicación | **No implementado** | No hay Prometheus, OpenTelemetry ni contadores propios. |
| Alertas | **No incluidas en el repo** | Deben configurarse en la plataforma de monitoreo. |
| Auditoría central | **No implementada** | Solo columnas de auditoría en entidades; no hay tabla de eventos ni historial de bajas. |
| Auditoría de accesos | Parcial | `AccessController` registra bloqueos, licencias inválidas y accesos denegados; no registra logins exitosos. |
| Auditoría de administración | **No implementada como evento** | Crear/editar/borrar licencias, usuarios, catálogos o monedas no genera un evento de auditoría dedicado. |
| CI | Existe workflow | `.github/workflows/ci.yml` corre build, tests, integración, vulnerabilidades y `gitleaks`. No es monitoreo de producción. |

### 1.1. Qué se registra hoy

- **Arranque:** un evento de nivel `Error` con el texto `- Environment: <ambiente>`. Es un log de diagnóstico mal clasificado; no confundirlo con una falla.
- **Errores de controlador:** `HandleException` registra usuario, controlador, endpoint, mensaje funcional, excepción, stack trace y path. No registra un ID de correlación global.
- **Acceso:** bloqueo de login tras 3 intentos (warning), licencia deshabilitada/expirada (error), permisos insuficientes (error).
- **Satélite:** errores de actualización/health; warnings si Copernicus no está configurado.
- **DataProtection:** error al crear/usar el key ring (`ERROR EN LA KEY`).
- **Excepción no manejada:** `UseExceptionHandler` registra `Error no manejado`.

### 1.2. Qué no se registra hoy

- Requests exitosos y latencia por endpoint.
- Login exitoso y logout (solo fallos/bloqueos).
- Acciones administrativas exitosas (crear/editar/borrar).
- Identificador de correlación en todos los eventos.
- Consultas SQL lentas o errores de SQL con contexto de request.
- Métricas de uso, saturación o colas.
- Intentos de acceso cross-tenant que no terminan en excepción.

---

## 2. Logs: operación

### 2.1. Ubicación y rotación

La aplicación escribe en:

```text
<content-root>/logs/logfile.txt
<content-root>/logs/logfileYYYYMM.txt   (rolling mensual)
```

`retainedFileCountLimit: 3` significa que conserva hasta 3 archivos. Con rolling mensual, la retención efectiva es de pocos meses, no de un año.

Recomendaciones:

- Recolectar los logs con un agente de la plataforma (Filebeat/Promtail/OMS/agente del hosting) antes de que roten.
- Si el content root se reemplaza en cada deploy, usar un junction/copia persistente para `logs` o desplegar en un directorio estable. Ver `runbook-despliegue.md`, sección 7.1.
- No habilitar `stdoutLogEnabled=true` de forma permanente en producción. El `web.config` del repositorio ya lo tiene en `false`; verificar la copia publicada. Puede generar archivos grandes y duplicar información.
- Asegurar ACL: la cuenta de la app escribe; el resto solo lee si es necesario.
- No incluir secretos, tokens, contraseñas ni cuerpos completos de request en logs.

### 2.2. Consultas útiles

```powershell
# Archivos más recientes
Get-ChildItem ".\logs\logfile*.txt" -ErrorAction SilentlyContinue |
  Sort-Object LastWriteTime -Descending |
  Select-Object -First 5 Name, LastWriteTime, Length

# Últimos errores/fatales
Select-String -Path ".\logs\logfile*.txt" -Pattern "\[FTL\]|\[ERR\]|Exception|TenantViolation" |
  Select-Object -Last 100

# Errores de SQL / login
Select-String -Path ".\logs\logfile*.txt" -Pattern "Login failed|SqlException|Cannot open database|timeout" |
  Select-Object -Last 50
```

Notas:

- El formato exacto del nivel puede variar; buscá también `Fatal`, `Error`, `Exception`.
- No pegues líneas completas con datos personales en tickets públicos.
- Si el archivo no existe, revisá permisos y el content root; el sink puede estar fallando.

### 2.3. Niveles

Para cambiar el nivel mínimo hay que editar `Program.cs` (cambio de código, fuera de este runbook). Si se necesita más detalle temporalmente:

- Evaluar una rama/hotfix con nivel `Information` y sink acotado.
- No dejar `Debug` en producción.
- No loguear queries completas con datos de usuario.

---

## 3. Health checks

### 3.1. `/health` (liveness + SQL)

```http
GET /health
```

Respuesta actual:

```json
{
  "status": "Healthy"
}
```

Características:

- Anónimo.
- `SqlConnectivityHealthCheck` abre una conexión SQL directa (`SELECT 1`) con timeout
  de conexión de 3 s, timeout total de 5 s y sin estrategia de reintentos de EF Core.
  Responde `Healthy` (`200`) o `Unhealthy` (`503`) sin exponer detalles de conexión.
- No valida DataProtection, RLS, permisos del login ni la versión del esquema.

Uso correcto:

- **Readiness básico** de aplicación + SQL.
- Alerta de disponibilidad.
- El smoke de go-live debe incluir login y una consulta real con la licencia.
- No reemplaza un chequeo de DataProtection ni de RLS.

### 3.2. `/satelite/health`

```http
GET /satelite/health
```

Respuesta:

```json
{
  "status": "healthy",
  "service": "satelite",
  "timestamp": "...",
  "copernicusConnected": true
}
```

Características:

- Anónimo, con rate limit propio (`satelite-health`: 10/min por IP).
- Llama a Copernicus y obtiene un token OAuth.
- Devuelve HTTP 200 incluso cuando `status` es `unhealthy`.
- Puede tardar por timeout/retry/circuit breaker del `HttpClient` (60 s, 3 reintentos y circuit breaker).

Uso correcto:

- Monitorear el **campo `status`** y `copernicusConnected`, no solo el código HTTP.
- Si el proveedor está degradado, no confundir con una caída de AgroForm.
- Considerar restringir el acceso a este endpoint en el reverse proxy si se quiere evitar exposición de estado.

### 3.3. Readiness ampliado (propuesto)

`/health` ya verifica SQL. Para producción se recomienda agregar `/health/ready` que también verifique:

- Conexión a SQL con `agroform_app`.
- Existencia/estado de la política RLS.
- Acceso de escritura al key ring de DataProtection.
- (Opcional) Conectividad con Copernicus, como dependencia no bloqueante.

Mientras no exista, el smoke de despliegue debe incluir login y una consulta real. Ver `runbook-despliegue.md`, sección 8.

### 3.4. Comandos de verificación

```powershell
# Liveness
$r = Invoke-WebRequest "https://<host>/health" -UseBasicParsing
$r.StatusCode
$r.Content

# Satélite: mirar el JSON
$s = Invoke-RestMethod "https://<host>/satelite/health"
$s | ConvertTo-Json

# Login page (prueba mínima de que el pipeline MVC responde)
$l = Invoke-WebRequest "https://<host>/Access/Login" -UseBasicParsing
$l.StatusCode
```

Para una prueba real de base, usar login desde navegador y cargar un listado, o ejecutar una consulta con `agroform_app` y `SESSION_CONTEXT`:

```sql
EXEC sys.sp_set_session_context @key = N'IdLicencia', @value = 1, @read_only = 0;
SELECT COUNT(*) FROM dbo.Campos;
```

---

## 4. Métricas propuestas

No hay endpoint de métricas en la aplicación. Las fuentes disponibles son:

- IIS/reverse proxy: requests, status, latencia, bytes.
- SQL Server: CPU, IO, waits, conexiones, deadlocks, tamaño, backups.
- Sistema operativo: CPU, memoria, disco, red.
- Logs de aplicación: errores y eventos de negocio.
- Health checks: liveness y satélite.

### 4.1. Métricas mínimas por dashboard

| Dashboard | Métricas | Fuente |
|---|---|---|
| Disponibilidad | Uptime, requests/min, 5xx %, P95 de latencia | IIS/proxy/APM |
| Errores | Top endpoints 5xx, excepciones por tipo, `TenantViolationException` | Logs + proxy |
| Seguridad | Logins fallidos, bloqueos, 401, 403, 429, API key inválida | Logs + proxy |
| SQL | CPU, IO, waits, conexiones, deadlocks, tamaño, espacio de log | SQL Server |
| Backups | Último full/diff/log, duración, verificación, espacio | SQL Server/msdb + scheduler |
| Satélite | `status`, latencia, tasa de error, tiles servidos/cacheados | `/satelite/health` + logs/proxy |
| Negocio | Licencias activas, usuarios activos, campañas, registros por licencia | SQL (solo agregados) |

### 4.2. Consultas de métricas de SQL

```sql
-- Tamaño de la base y espacio libre en el volumen (si se tienen permisos)
SELECT
    DB_NAME() AS Base,
    SUM(size) * 8 / 1024 AS TamanoMB
FROM sys.database_files;

-- Estado de la política RLS
SELECT name, is_enabled
FROM sys.security_policies;

-- Predicados RLS (conteo)
SELECT COUNT(*) AS Predicados
FROM sys.security_predicates;

-- FKs no confiables
SELECT name, is_not_trusted
FROM sys.foreign_keys
WHERE is_not_trusted = 1;

-- Sesiones activas por login (aproximado)
SELECT login_name, COUNT(*) AS Sesiones
FROM sys.dm_exec_sessions
WHERE is_user_process = 1
GROUP BY login_name;
```

No consultes datos personales para métricas. Usá agregados y excluí emails/nombres.

---

## 5. Alertas mínimas

Los umbrales son un punto de partida; ajustalos con la línea base de staging y producción. No los dejes sin dueño.

| ID | Alerta | Condición propuesta | Severidad | Acción inicial |
|---|---|---|---|---|
| A01 | Sitio caído | `/health` falla 3 veces consecutivas (90 s) o timeout | P1 | Revisar app pool, proceso, logs, TLS. |
| A02 | Errores 5xx | > 2% de requests en 5 min, o > 20 errores 5xx en 5 min | P1 | Ver logs, endpoint, SQL. |
| A03 | Login imposible | > 10 fallos de login en 5 min o quejas de varios usuarios | P1 | Revisar SQL, licencia, cookies, DataProtection. |
| A04 | SQL no disponible | `sqlcmd`/monitor de conexión falla 2 veces | P1 | Revisar SQL, red, login, pool. |
| A05 | RLS deshabilitada | `sys.security_policies` sin política habilitada | P1 (seguridad) | Detener cambios, revisar script/política, abrir incidente. |
| A06 | Backup fallido | Job con error o último full > 8 días / log > 30 min | P1 | Ejecutar backup manual, verificar restore. |
| A07 | Disco | < 15% libre en datos, logs o backups | P1/P2 | Liberar espacio seguro, ampliar volumen. |
| A08 | Certificado TLS | Vence en < 30 días o error de cadena | P2 | Renovar e instalar. |
| A09 | Satélite degradado | `status: unhealthy` > 30 min | P2 | Revisar Copernicus, credenciales, circuit breaker. |
| A10 | API key inválida | > 10 respuestas 401/503 en `/api/automation/*` o satélite en 5 min | P2 | Revisar rotación, consumidores, reloj, licencia inactiva/prueba vencida y disponibilidad de auth/DB (503). |
| A11 | Violación de tenant | Cualquier `TenantViolationException` en logs | P1/P2 (seguridad) | Investigar usuario, endpoint, datos; preservar logs. |
| A12 | DataProtection | `ERROR EN LA KEY` o fallo de escritura del key ring | P1 | Revisar ACL, disco, path; los usuarios pueden perder sesión. |
| A13 | Logs sin crecer | Archivo de log no se actualiza en 24 h con tráfico | P2 | Revisar permisos, sink, disco. |
| A14 | Pool agotado | > 80% de conexiones del pool o timeouts de SQL | P2 | Revisar consultas lentas, fugas, tamaño de pool. |
| A15 | Tasa de 429 | > 50 respuestas 429 en 5 min | P3 | Revisar jobs satelitales y rate limit por lote. |

### 5.1. Reglas de notificación

- **P1:** page inmediato al on-call + Release Manager + DBA. Si hay fuga de datos, incluir Seguridad.
- **P2:** ticket y notificación al equipo; respuesta en horario laboral o guardia según criticidad.
- **P3:** ticket para el próximo ciclo.

Cada alerta debe incluir:

- Ambiente, host y timestamp.
- Endpoint/consulta y código de error.
- Request ID si existe.
- Enlace al dashboard y al runbook.
- No incluir secretos ni datos personales.

### 5.2. Prueba de alertas

Antes del go-live:

- [ ] Apagar el sitio en staging y confirmar A01.
- [ ] Provocar un 500 controlado y confirmar A02.
- [ ] Fallar un login 3 veces y confirmar el evento de bloqueo.
- [ ] Detener SQL y confirmar A04.
- [ ] Deshabilitar la política RLS en staging y confirmar A05.
- [ ] Simular un backup fallido y confirmar A06.
- [ ] Probar el canal de guardia con un mensaje de prueba.

---

## 6. Diagnóstico de incidentes

### 6.1. Flujo recomendado

1. **Definir el impacto:** ¿todo el sitio, una licencia, un endpoint, un job?
2. **Confirmar disponibilidad:** `/health`, `/Access/Login`, DNS/TLS.
3. **Revisar el proceso:** app pool/servicio, eventos del host, memoria/CPU.
4. **Revisar logs:** últimos `Fatal`, `Error`, `Exception`, `TenantViolation`, `Login failed`.
5. **Revisar SQL:** conexión con `agroform_app`, espacio, bloqueos, política RLS.
6. **Revisar dependencias:** Copernicus, DolarApi, red, certificado.
7. **Revisar cambios recientes:** deploy, rotación, script, configuración.
8. **Decidir:** fix forward, rollback o restore. Ver `runbook-despliegue.md`, sección 10.
9. **Preservar evidencia:** logs, timestamps, request IDs, consultas; no borrar.
10. **Comunicar:** estado, impacto, próxima actualización.

### 6.2. Síntomas y causas probables

| Síntoma | Revisar primero | Causa probable |
|---|---|---|
| Todos los usuarios deslogueados | DataProtection, deploy, disco | Key ring perdido/no escribible, cookies nuevas. |
| 500 en todas las páginas | SQL, logs, app pool | Base caída, cadena inválida, migración incompleta. |
| Una licencia no ve datos | RLS, claims, campaña | `SESSION_CONTEXT` ausente, política, filtro de campaña. |
| Usuario ve datos de otra licencia | RLS, query filters, logs | **Incidente de seguridad**: detener, preservar, escalar. |
| `Login failed for user 'agroform_app'` | SQL login, password, rotación | Credencial rotada sin actualizar config, login deshabilitado. |
| `The target principal name is incorrect` / TLS | Certificado, binding | Certificado vencido o nombre incorrecto. |
| `Cannot open database` | Estado de la base, permisos | Restore incompleto, usuario huérfano, DB offline. |
| Satélite lento/falla | `/satelite/health`, Copernicus | Token/secret inválido, cuota, circuit breaker. |
| Jobs con 401 | API key usada, prefijo, `ApiKeysLicencia` | API key de licencia revocada/rotada/expirada, licencia inactiva/prueba vencida, o se intentó usar `Automation:ApiKey` global en `/satelite/*`. Si el fallo es `503`, reintentar: auth/DB no disponible. |
| `TenantViolationException` | Logs, usuario, endpoint | Intento cross-tenant, bug, datos inconsistentes. |

### 6.3. Evidencia mínima de un incidente

- Fecha/hora de inicio y detección (zona Argentina).
- Versión/commit desplegado.
- Usuarios/ licencias afectadas (sin datos personales innecesarios).
- Requests/endpoints y códigos.
- Extracto de logs con Request ID si existe.
- Consultas SQL y resultados agregados.
- Acciones tomadas y resultado.
- Backups/restores usados.
- Comunicaciones enviadas.

---

## 7. Auditoría

### 7.1. Estado actual

- Las entidades heredan columnas de auditoría: `RegistrationDate`, `RegistrationUser`, `ModificationDate`, `ModificationUser`.
- El write guard y `AplicarAuditoria` completan usuario/fecha en altas y modificaciones.
- **No hay** tabla de auditoría central, historial de valores anteriores, registro de bajas ni eventos de acciones administrativas exitosas.
- Los logs no son un registro de auditoría inmutable: rotan y se pueden modificar.
- `RegistrationUser`/`ModificationUser` pueden quedar vacíos en jobs o scopes de sistema.

### 7.2. Auditoría mínima propuesta

Antes de un uso regulado, implementar un registro append-only con:

| Campo | Ejemplo |
|---|---|
| `Id` | UUID |
| `Fecha` | UTC + hora Argentina |
| `UsuarioId` / `UserName` | Actor |
| `IdLicencia` | Licencia afectada |
| `Entidad` | `Usuario`, `Licencia`, `Campo`, etc. |
| `EntidadId` | ID |
| `Accion` | `Create`, `Update`, `Delete`, `Login`, `PermissionDenied` |
| `Resultado` | `Success`, `Failure` |
| `RequestId` | Correlación |
| `Ip` / `UserAgent` | Si la política lo permite |
| `Cambios` | Diff mínimo, sin secretos |

Requisitos:

- Escritura en un almacén separado o tabla append-only.
- Retención mínima de 1 año (ajustar por requisito legal).
- Acceso de solo lectura para auditoría; sin update/delete.
- No registrar contraseñas, tokens, connection strings ni datos sensibles completos.
- Revisión mensual de accesos administrativos y cambios de permisos.

### 7.3. Consultas de auditoría por columnas

Mientras no exista la tabla central, usar las columnas de auditoría:

```sql
-- Últimos cambios de usuarios
SELECT TOP (50)
    Id, IdLicencia, Email, Rol, Activo, SuperAdmin,
    RegistrationDate, RegistrationUser,
    ModificationDate, ModificationUser
FROM dbo.Usuarios
ORDER BY COALESCE(ModificationDate, RegistrationDate) DESC;

-- Últimos cambios de licencias
SELECT TOP (50)
    Id, RazonSocial, Activo, EsPrueba, FechaFinPrueba,
    RegistrationDate, RegistrationUser,
    ModificationDate, ModificationUser
FROM dbo.Licencias
ORDER BY COALESCE(ModificationDate, RegistrationDate) DESC;
```

No otorgues acceso directo a estas consultas a usuarios de negocio; usá un rol de solo lectura y datos agregados.

### 7.4. Auditoría de SQL Server

Además de la aplicación, evaluar:

- SQL Server Audit para `CREATE/ALTER/DROP` de logins, usuarios, roles y políticas.
- Auditoría de cambios de permisos (`GRANT/REVOKE`).
- Alertas de `DBCC` y de cambios de recovery model.
- Registro de accesos al backup y al key ring.

Esto lo configura el DBA; no está en el repositorio.

---

## 8. Brechas y plan de mejora

| Brecha | Impacto | Prioridad | Recomendación |
|---|---|---|---|
| `/health` no prueba DataProtection/RLS | Falso positivo de readiness | Alta | Mantener smoke de login/consulta y agregar `/health/ready` con chequeos de DataProtection/RLS. |
| Sin request logging | Difícil correlacionar errores y latencia | Alta | Agregar `UseSerilogRequestLogging` con método, path, status y duración; enriquecer con usuario/licencia. |
| Sin Request ID global | Diagnóstico lento | Alta | Propagar `TraceIdentifier`/Activity y devolverlo en errores. |
| Nivel mínimo `Warning` | No hay trazas de operaciones normales | Media | Evaluar `Information` para eventos de negocio seleccionados, sin datos sensibles. |
| Sin métricas de aplicación | No se ve saturación ni latencia por endpoint | Media | OpenTelemetry/Prometheus o APM; mientras tanto, usar IIS/proxy. |
| Sin tabla de auditoría | No hay historial de cambios ni bajas | Alta (si hay requisito regulatorio) | Implementar registro append-only y revisión mensual. |
| Sin alertas en el repo | Depende de configuración manual | Alta | Configurar y probar las alertas de la sección 5. |
| Logs solo en archivo local | Se pierden en deploy/incidente | Media | Recolectar a un sink central con retención. |
| `TenantViolationException` no tiene alerta dedicada | Posible fuga no detectada | Alta | Alerta P1/P2 y revisión de seguridad. |
| Sin auditoría de logins exitosos | No se puede reconstruir acceso | Media | Loguear login/logout exitoso con usuario, IP y resultado. |

Las mejoras que requieren cambio de código no forman parte de este entregable documental. Deben entrar en el plan de release con tests.

---

## 9. Checklist de observabilidad para el go-live

- [ ] Recolección de logs configurada y verificada.
- [ ] Retención de logs definida (mínimo 90 días; ideal 1 año).
- [ ] `/health` monitoreado cada 30–60 s.
- [ ] `/satelite/health` monitoreado por JSON, no solo HTTP.
- [ ] Monitoreo de SQL: conexión, CPU, IO, espacio, deadlocks.
- [ ] Monitoreo de backups: full/diff/log y verificación.
- [ ] Alertas A01–A12 configuradas y probadas.
- [ ] Canal de guardia y escalamiento probados.
- [ ] Dashboard de disponibilidad y seguridad publicado.
- [ ] Consulta diaria de política RLS y FKs no confiables.
- [ ] Revisión semanal de `TenantViolationException`, 401/403/429 y logins fallidos.
- [ ] Auditoría de acciones administrativas definida (aunque sea manual al inicio).
- [ ] Evidencia de incidentes y retención documentada.
- [ ] Responsable de observabilidad asignado.

---

## 10. Referencias

- `AgroForm.Web/Program.cs` — Serilog, health check, DataProtection, middleware.
- `AgroForm.Web/Controllers/AccessController.cs` — logs de login, licencia y permisos.
- `AgroForm.Web/Controllers/SateliteController.cs` — health satelital y rate limit.
- `AgroForm.Data/DBContext/AppDbContext.cs` — auditoría y write guard.
- `AgroForm.Data/Security/TenantSessionContextInterceptor.cs` — `SESSION_CONTEXT`.
- `Script SQL/rls_multitenancy.sql` — política y verificación.
- `.github/workflows/ci.yml` — pipeline de calidad y `gitleaks`.
- `runbook-despliegue.md`, `runbook-backup-restore.md`, `runbook-rotacion-secretos.md`, `uat-go-live.md`.
