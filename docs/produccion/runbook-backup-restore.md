# Runbook de backup y restore — AgroForm

- **Objetivo:** proteger los datos de AgroForm y recuperarlos con un procedimiento reproducible, medido y auditable.
- **Audiencia:** DBA, Infraestructura/SRE, Release Manager y Seguridad.
- **Alcance:** base `AgroForm`, key ring de DataProtection, artefacto de aplicación y configuración. La caché de tiles y los logs no son críticos para la recuperación, pero deben considerarse para el diagnóstico.
- **Documentos relacionados:** [Despliegue](runbook-despliegue.md), [Rotación de secretos](runbook-rotacion-secretos.md), [Observabilidad](observabilidad.md), [UAT y go-live](uat-go-live.md).

> **Estado actual:** el repositorio **no** configura backups automáticos, SQL Server Agent, almacenamiento externo ni alertas de backup. Este runbook define el procedimiento y los objetivos; la implementación y la evidencia deben quedar en la plataforma de base de datos. Los valores de RPO/RTO son propuestos y no fueron medidos en esta documentación.

---

## 1. Modelo de recuperación

### 1.1. Qué se respalda

| Activo | Crítico | Método | Notas |
|---|---|---|---|
| Base `AgroForm` | Sí | Full + diferencial + log | El esquema incluye tablas, FKs, políticas RLS, funciones y datos. |
| Key ring de DataProtection | Sí | Copia del directorio `DataProtection__KeysPath` | Sin él, se invalidan cookies/antiforgery y los usuarios deben volver a iniciar sesión. |
| Secretos de aplicación | Sí | Bóveda de secretos / variables de entorno | No se respaldan en el mismo lugar que la base. Ver `runbook-rotacion-secretos.md`. |
| Artefacto de aplicación | Sí | Repositorio de artefactos + hash | Permite reconstruir la versión exacta. |
| Configuración del host | Sí | Documentación/Infra as Code | Variables, bindings, certificado, app pool. |
| Logs | No crítico | Recolección externa | Sirven para auditoría/diagnóstico; no reemplazan el backup. |
| Caché de tiles | No | Se regenera | `Copernicus__TileCacheRoot`. |
| Backups de SQL | Sí | Local + offsite + inmutable | Cifrados y con retención. |

### 1.2. Dónde guardar

Regla **3-2-1**:

- **3** copias (producción + backup local + backup offsite).
- **2** medios/sistemas distintos.
- **1** copia fuera del sitio o inmutable.

Requisitos:

- Volumen de backup separado del volumen de datos.
- Copia offsite o en almacenamiento inmutable (Object Lock/WORM) para ransomware.
- Cifrado en reposo y en tránsito.
- Acceso restringido a DBA/Seguridad; el backup contiene datos y hashes de contraseñas.
- Verificación automática de que el backup se creó y de que se puede leer (`RESTORE VERIFYONLY`).
- Retención documentada y probada; no borrar el último backup bueno.

### 1.3. Recovery model

Verificar:

```sql
SELECT name, recovery_model_desc, log_reuse_wait_desc
FROM sys.databases
WHERE name = N'AgroForm';
```

Para permitir backups de log y point-in-time:

```sql
ALTER DATABASE [AgroForm] SET RECOVERY FULL;
```

Después de cambiar a `FULL`, tomar un backup full inmediato; sin él, la cadena de logs no es válida. Si la base está en `SIMPLE`, el RPO de 15 minutos no se puede cumplir con logs.

> El cambio de recovery model es una decisión de DBA. Registralo y verificá el impacto en el crecimiento del log.

---

## 2. RPO y RTO propuestos

Estos valores son **objetivos** para el go-live. Deben validarse con un simulacro y ajustarse según el tamaño real de la base, la infraestructura y el equipo.

| Escenario | RPO propuesto | RTO propuesto | Supuestos |
|---|---:|---:|---|
| Error lógico (DELETE/UPDATE masivo) | ≤ 15 min | 2–4 h | Log backups cada 15 min; se restaura a un punto anterior. |
| Corrupción de la base | ≤ 15 min | 4 h | `DBCC CHECKDB` y backup verificado; se restaura en el mismo servidor o uno de reemplazo. |
| Pérdida de la instancia | ≤ 15 min | 4–8 h | Hay un SQL Server de reemplazo y los backups offsite están accesibles. |
| Ransomware | Último backup limpio (≤ 24 h) | 8–24 h | Copia inmutable/offsite no comprometida; se reconstruye el host. |
| Pérdida del key ring | 0 (copia) | 1–2 h | Se conserva una copia segura; si no, los usuarios deben reautenticarse. |
| Pérdida total del sitio | ≤ 24 h | 24–48 h | Plan de continuidad de infraestructura; no cubierto por este repositorio. |

**Medición:** en cada simulacro registrar el tiempo real de restore, la validación y la cantidad de datos recuperados. Un RTO no medido es una aspiración, no un compromiso.

---

## 3. Política de backups propuesta

| Tipo | Frecuencia | Horario propuesto | Retención | Propósito |
|---|---|---|---|---|
| Full | Semanal | Domingo 02:00 | 12 semanas | Base de la cadena. |
| Diferencial | Diario | Lunes a sábado 02:00 | 14 días | Reduce el tiempo de restore. |
| Log | Cada 15 min | 24×7 | 14 días | RPO de 15 min y point-in-time. |
| Full mensual | Mensual | Primer domingo 03:00 | 12 meses | Retención de largo plazo. |
| `COPY_ONLY` pre-cambio | Antes de cada deploy/migración | Manual | Hasta cerrar el cambio + 30 días | Punto de rollback sin romper la cadena diferencial. |
| Key ring | Diario + antes de rotar | 02:30 | 90 días + copia segura | Recuperar autenticación. |

Ajustar según tamaño, ventana y costo. Si la base es pequeña, un full diario puede ser más simple que una cadena de diferenciales; la decisión debe quedar escrita.

### 3.1. Full semanal

```sql
BACKUP DATABASE [AgroForm]
TO DISK = N'D:\Backups\AgroForm\FULL\AgroForm_FULL_20261209_020000.bak'
WITH INIT,
     COMPRESSION,
     CHECKSUM,
     STATS = 10;
```

- `INIT` sobrescribe el archivo; usá un nombre único por backup.
- `COMPRESSION` solo si la edición lo soporta y el CPU lo permite.
- `CHECKSUM` agrega verificación de páginas; incrementa el costo, pero es recomendable.

### 3.2. Diferencial diario

```sql
BACKUP DATABASE [AgroForm]
TO DISK = N'D:\Backups\AgroForm\DIFF\AgroForm_DIFF_20261210_020000.bak'
WITH DIFFERENTIAL,
     INIT,
     COMPRESSION,
     CHECKSUM,
     STATS = 10;
```

Un diferencial se basa en el último full. Si se toma un full nuevo, la cadena de diferenciales anteriores deja de ser la base.

### 3.3. Log cada 15 minutos

```sql
BACKUP LOG [AgroForm]
TO DISK = N'D:\Backups\AgroForm\LOG\AgroForm_LOG_20261209_021500.trn'
WITH INIT,
     COMPRESSION,
     CHECKSUM,
     STATS = 10;
```

- Requiere recovery model `FULL` o `BULK_LOGGED`.
- No truncar el log con `SHRINKFILE` como rutina; programá backups de log.
- Monitorear `log_reuse_wait_desc`; si queda en `LOG_BACKUP`, los logs no se están tomando.

### 3.4. Backup `COPY_ONLY` antes de un cambio

```sql
BACKUP DATABASE [AgroForm]
TO DISK = N'D:\Backups\AgroForm\PRE_DEPLOY\AgroForm_PRE_20261209_180000.bak'
WITH COPY_ONLY,
     COMPRESSION,
     CHECKSUM,
     STATS = 10;
```

`COPY_ONLY` no altera la base diferencial. Es el backup recomendado antes de un deploy o script de esquema.

### 3.5. Tail-log antes de un restore

Si la base está dañada pero el log está accesible:

```sql
BACKUP LOG [AgroForm]
TO DISK = N'D:\Backups\AgroForm\TAIL\AgroForm_TAIL_20261209_190000.trn'
WITH NO_TRUNCATE,
     CHECKSUM,
     STATS = 10;
```

`NO_TRUNCATE` permite copiar el log aunque la base no esté disponible. Si la base está destruida, puede no ser posible; documentar el RPO real.

### 3.6. Cifrado de backups

Si no se usa TDE, evaluar backup cifrado:

```sql
BACKUP DATABASE [AgroForm]
TO DISK = N'D:\Backups\AgroForm\FULL\AgroForm_FULL_20261209_020000.bak'
WITH INIT, COMPRESSION, CHECKSUM,
     ENCRYPTION (ALGORITHM = AES_256, SERVER CERTIFICATE = [<certificado-backup>]);
```

Requisitos:

- Crear y respaldar el certificado de backup antes de usarlo. Sin el certificado y su clave privada, el backup es irrecuperable.
- Guardar el certificado en un almacén seguro, separado del backup.
- Probar el restore con el certificado en un ambiente aislado.

Si se usa TDE, los backups heredan el cifrado; también hay que custodiar el certificado TDE y la clave maestra.

---

## 4. Automatización

### 4.1. SQL Server Agent (si está disponible)

Jobs sugeridos:

| Job | Paso | Schedule |
|---|---|---|
| `AgroForm - Full semanal` | `BACKUP DATABASE ...` | Domingo 02:00 |
| `AgroForm - Diferencial diario` | `BACKUP DATABASE ... WITH DIFFERENTIAL` | Lun–Sáb 02:00 |
| `AgroForm - Log cada 15 min` | `BACKUP LOG ...` | Cada 15 min |
| `AgroForm - Verify` | `RESTORE VERIFYONLY` del último backup | Después de cada job o diario |
| `AgroForm - Limpieza` | Borrar archivos fuera de retención | Diario 04:00 |

Configurar notificación por email/webhook al operador. Un job que falla en silencio no es un backup.

### 4.2. Sin SQL Server Agent (Express o hosting)

Usar el Programador de tareas de Windows o un scheduler externo con `sqlcmd`. Ejemplo de script `backup-agroform.ps1` (adaptar rutas y credenciales; no guardar contraseñas en el script). Si la edición de SQL Server no soporta compresión de backup, quitá `COMPRESSION` de las sentencias:

```powershell
param(
    [ValidateSet('FULL', 'DIFF', 'LOG')]
    [string]$Tipo = 'FULL'
)

$server = $env:AGROFORM_SQL_SERVER
$db = 'AgroForm'
$root = 'D:\Backups\AgroForm'
$ts = Get-Date -Format 'yyyyMMdd_HHmmss'

if (-not (Get-Command sqlcmd -ErrorAction SilentlyContinue)) {
    throw 'sqlcmd no está en PATH'
}

foreach ($sub in @('FULL', 'DIFF', 'LOG')) {
    New-Item -ItemType Directory -Force -Path (Join-Path $root $sub) | Out-Null
}

switch ($Tipo) {
    'FULL' {
        $file = Join-Path $root "FULL\AgroForm_FULL_$ts.bak"
        $sql = "BACKUP DATABASE [$db] TO DISK = N'$file' WITH INIT, COMPRESSION, CHECKSUM, STATS = 10;"
    }
    'DIFF' {
        $file = Join-Path $root "DIFF\AgroForm_DIFF_$ts.bak"
        $sql = "BACKUP DATABASE [$db] TO DISK = N'$file' WITH DIFFERENTIAL, INIT, COMPRESSION, CHECKSUM, STATS = 10;"
    }
    'LOG' {
        $file = Join-Path $root "LOG\AgroForm_LOG_$ts.trn"
        $sql = "BACKUP LOG [$db] TO DISK = N'$file' WITH INIT, COMPRESSION, CHECKSUM, STATS = 10;"
    }
}

sqlcmd -S $server -E -b -Q $sql
if ($LASTEXITCODE -ne 0) { throw "Falló el backup $Tipo" }

sqlcmd -S $server -E -b -Q "RESTORE VERIFYONLY FROM DISK = N'$file' WITH CHECKSUM;"
if ($LASTEXITCODE -ne 0) { throw "Falló la verificación $Tipo" }
```

- Usar autenticación integrada o un secreto del scheduler; no incrustar la contraseña.
- Redirigir la salida a un log y alertar si `$LASTEXITCODE` no es 0.
- Probar el script en staging antes de programarlo.

### 4.3. Monitoreo de backups

Consultar el historial (requiere acceso a `msdb`):

```sql
SELECT TOP (30)
    b.database_name,
    b.type,
    b.backup_finish_date,
    b.backup_size / 1024 / 1024 AS TamanoMB,
    m.physical_device_name
FROM msdb.dbo.backupset b
JOIN msdb.dbo.backupmediafamily m ON m.media_set_id = b.media_set_id
WHERE b.database_name = N'AgroForm'
ORDER BY b.backup_finish_date DESC;
```

Alertas mínimas:

- Último full > 8 días.
- Último diferencial > 36 horas (si aplica).
- Último log > 30 minutos (si RPO = 15 min).
- Cualquier job con error.
- `RESTORE VERIFYONLY` fallido.
- Espacio libre en el volumen de backups < 20%.

---

## 5. Prueba de restore (simulacro)

Frecuencia propuesta: **mensual** para un restore completo y **trimestral** para un restore en un servidor distinto. Registrar el resultado.

### 5.1. Preparación

1. Elegir una cadena: full + diferencial + logs.
2. Verificar que los archivos existen y son legibles.
3. Confirmar espacio para una base de prueba.
4. Usar un servidor/instancia aislada o una base con nombre `AgroForm_RestoreTest_<fecha>`.
5. No restaurar sobre `AgroForm` productiva durante el simulacro.
6. Coordinar con el equipo para no afectar el negocio.

### 5.2. Inspeccionar el backup

```sql
RESTORE HEADERONLY
FROM DISK = N'D:\Backups\AgroForm\FULL\AgroForm_FULL_20261209_020000.bak';

RESTORE FILELISTONLY
FROM DISK = N'D:\Backups\AgroForm\FULL\AgroForm_FULL_20261209_020000.bak';
```

`FILELISTONLY` devuelve los nombres lógicos (`LogicalName`) y físicos. Usalos en `MOVE`.

### 5.3. Restaurar en una base de prueba

```sql
RESTORE DATABASE [AgroForm_RestoreTest_20261209]
FROM DISK = N'D:\Backups\AgroForm\FULL\AgroForm_FULL_20261209_020000.bak'
WITH
    MOVE N'AgroForm'     TO N'D:\Restore\AgroForm_RestoreTest_20261209.mdf',
    MOVE N'AgroForm_log' TO N'D:\Restore\AgroForm_RestoreTest_20261209.ldf',
    NORECOVERY,
    REPLACE,
    STATS = 10;
```

Si hay diferencial:

```sql
RESTORE DATABASE [AgroForm_RestoreTest_20261209]
FROM DISK = N'D:\Backups\AgroForm\DIFF\AgroForm_DIFF_20261210_020000.bak'
WITH NORECOVERY, STATS = 10;
```

Logs, en orden:

```sql
RESTORE LOG [AgroForm_RestoreTest_20261209]
FROM DISK = N'D:\Backups\AgroForm\LOG\AgroForm_LOG_20261210_021500.trn'
WITH NORECOVERY, STATS = 10;

-- Repetir para cada log hasta el punto deseado.
```

Para point-in-time:

```sql
RESTORE LOG [AgroForm_RestoreTest_20261209]
FROM DISK = N'D:\Backups\AgroForm\LOG\AgroForm_LOG_20261210_023000.trn'
WITH RECOVERY, STOPAT = '2026-12-10T02:29:00', STATS = 10;
```

Si no hay más logs:

```sql
RESTORE DATABASE [AgroForm_RestoreTest_20261209] WITH RECOVERY;
```

Notas:

- `STOPAT` usa la hora del servidor SQL; confirmar zona horaria.
- No usar `REPLACE` sobre una base productiva sin aprobación y sin haber tomado tail-log.
- Si el restore falla por un log faltante, la cadena está rota; no forzar `RECOVERY` hasta entender el gap.

### 5.4. Verificación técnica del restore

```sql
DBCC CHECKDB (N'AgroForm_RestoreTest_20261209') WITH NO_INFOMSGS;
DBCC CHECKCONSTRAINTS WITH ALL_CONSTRAINTS;
```

Verificar objetos y estado:

```sql
USE AgroForm_RestoreTest_20261209;
GO

SELECT COUNT(*) AS Politicas FROM sys.security_policies;
SELECT name, is_enabled FROM sys.security_policies;

SELECT COUNT(*) AS FuncionesRLS
FROM sys.objects
WHERE name IN (N'fn_TenantStrictPredicate', N'fn_TenantOptionalPredicate', N'fn_TenantWritePredicate');

SELECT COUNT(*) AS FKsNoConfiables
FROM sys.foreign_keys
WHERE is_not_trusted = 1;
-- Esperado: 0 después de un restore limpio; si no, revisar.

SELECT COUNT(*) AS Usuarios FROM dbo.Usuarios;
SELECT COUNT(*) AS Licencias FROM dbo.Licencias;
SELECT COUNT(*) AS Campos FROM dbo.Campos;
SELECT COUNT(*) AS Lotes FROM dbo.Lotes;
SELECT COUNT(*) AS Campanias FROM dbo.Campanias;
```

Comparar los conteos contra la evidencia del backup (registrada al momento de tomarlo). No alcanza con que la base abra: los datos tienen que ser los esperados.

### 5.5. Verificación de RLS post-restore

Con el login `agroform_app`:

```sql
EXEC sys.sp_set_session_context @key = N'IdLicencia', @value = 1, @read_only = 0;
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 0, @read_only = 0;
SELECT COUNT(*) FROM dbo.Campos;

EXEC sys.sp_set_session_context @key = N'IdLicencia', @value = NULL, @read_only = 0;
SELECT COUNT(*) FROM dbo.Campos; -- esperado 0

EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;
SELECT COUNT(*) FROM dbo.Campos; -- esperado todas, con agroform_system
```

Verificar que `agroform_app` no sea `db_owner` ni `sysadmin`:

```sql
SELECT
    IS_ROLEMEMBER(N'db_owner', N'agroform_app') AS AppEsDbOwner,
    IS_ROLEMEMBER(N'agroform_app_role', N'agroform_app') AS AppTieneRol;
```

### 5.6. Verificación de aplicación contra el restore

1. Crear una configuración de staging que apunte a `AgroForm_RestoreTest_<fecha>`.
2. No cambiar la conexión de producción.
3. Iniciar una instancia de la aplicación con esa conexión.
4. Probar login, dashboard, labores, campaña y un reporte.
5. Verificar que no haya errores de RLS, FKs ni SP faltante.
6. Detener la instancia y eliminar la base de prueba después de guardar la evidencia.

### 5.7. Limpieza del simulacro

```sql
ALTER DATABASE [AgroForm_RestoreTest_20261209] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
DROP DATABASE [AgroForm_RestoreTest_20261209];
```

No borrar el backup usado; forma parte de la evidencia.

### 5.8. Registro del simulacro

| Campo | Valor |
|---|---|
| Fecha | |
| Responsable | |
| Backup full usado | |
| Diferencial usado | |
| Logs usados | |
| Hora del punto restaurado | |
| Inicio del restore | |
| Fin del restore | |
| Duración total | |
| `DBCC CHECKDB` | OK / falló |
| Conteos verificados | Sí / no |
| RLS verificada | Sí / no |
| App smoke | OK / falló |
| Incidentes | |
| Próximo simulacro | |

---

## 6. Restore en producción (recuperación real)

### 6.1. Restore en el mismo servidor

1. Declarar incidente y avisar a usuarios/soporte.
2. Detener la aplicación para evitar escrituras.
3. Si la base está accesible, tomar tail-log (`NO_TRUNCATE`).
4. Identificar el punto objetivo (último estado bueno antes del incidente).
5. Restaurar full + diferencial + logs con `NORECOVERY` hasta el punto.
6. Aplicar `RECOVERY` (o `STOPAT`).
7. Ejecutar `DBCC CHECKDB`.
8. Verificar logins/usuarios/roles y RLS.
9. Iniciar la aplicación.
10. Smoke y comunicación.
11. Tomar un backup full inmediato del estado recuperado.

> Si se restaura sobre la misma base, se pierden los datos posteriores al punto elegido. Aprobación explícita del Product Owner y del Release Manager.

### 6.2. Restore en un servidor nuevo

1. Instalar SQL Server compatible.
2. Restaurar la base con `MOVE` a las rutas del nuevo servidor.
3. Crear los logins `agroform_app` y `agroform_system` en el nuevo servidor (o ejecutar una copia adaptada de `rls_multitenancy.sql`).
4. Mapear los usuarios de la base a los logins:

```sql
USE AgroForm;
ALTER USER [agroform_app] WITH LOGIN = [agroform_app];
ALTER USER [agroform_system] WITH LOGIN = [agroform_system];
```

5. Verificar roles/miembros:

```sql
SELECT
    IS_ROLEMEMBER(N'agroform_app_role', N'agroform_app') AS AppRol,
    IS_ROLEMEMBER(N'agroform_system_role', N'agroform_system') AS SystemRol;
```

6. Verificar que la política RLS esté habilitada y que las funciones existan.
7. Configurar la aplicación con las nuevas cadenas.
8. Smoke.

> El script `rls_multitenancy.sql` es idempotente para logins/roles, pero hardcodea `USE AgroForm` y crea la política. Si la base restaurada tiene otro nombre, adaptá una copia. Si el usuario de base quedó huérfalo, `ALTER USER ... WITH LOGIN` es la corrección.

### 6.3. Restore de DataProtection

1. Detener la aplicación.
2. Restaurar el directorio del key ring desde la copia segura.
3. Verificar permisos de la cuenta de la aplicación.
4. Iniciar.
5. Probar login y una operación POST (antiforgery).
6. Si el key ring se perdió, los usuarios deberán volver a iniciar sesión; no es pérdida de datos de negocio.

El key ring se copia con `robocopy` o la herramienta de backup corporativa:

```powershell
robocopy "D:\AgroForm\keys" "\\<backup-share>\AgroForm\keys" /MIR /R:2 /W:5 /LOG:"D:\Logs\keys-backup.log"
```

- El share debe estar cifrado y con ACL restringida.
- No copies el key ring a un repositorio, ticket ni chat.
- Verificá el restore en un ambiente aislado antes de necesitarlo.

---

## 7. Verificación post-restore (checklist)

- [ ] `DBCC CHECKDB` sin errores.
- [ ] Conteos de tablas principales coinciden con la evidencia.
- [ ] `sys.security_policies` tiene la política habilitada.
- [ ] Las tres funciones RLS existen.
- [ ] `agroform_app` no es `db_owner` ni `sysadmin`.
- [ ] `agroform_system` es miembro de `agroform_system_role`.
- [ ] FKs compuestas existen y están confiables (`is_not_trusted = 0`).
- [ ] `sp_labores.sql` está aplicado y la pantalla de labores carga.
- [ ] Login de SuperAdmin y de licencia funciona.
- [ ] Aislamiento A/B verificado con SQL y con la UI.
- [ ] DataProtection restaurado y login/POST funcionan.
- [ ] Backups posteriores al restore programados y verificados.
- [ ] Monitoreo y alertas reconectados.
- [ ] Incidente documentado y comunicación enviada.

---

## 8. Situaciones especiales

### 8.1. Backup falla

1. No borrar el backup anterior.
2. Revisar espacio, permisos y error de SQL Server.
3. Ejecutar un backup manual a otra ruta.
4. Verificar con `RESTORE VERIFYONLY`.
5. Si el volumen está lleno, liberar espacio solo de archivos fuera de retención y con aprobación.
6. Abrir incidente; no esperar al próximo ciclo.

### 8.2. Corrupción detectada

1. Detener escrituras si es posible.
2. Ejecutar `DBCC CHECKDB` en la base afectada.
3. No ejecutar `REPAIR_ALLOW_DATA_LOSS` sin backup verificado y aprobación.
4. Restaurar en una base nueva y comparar.
5. Si hay que hacer failover, seguir el plan de infraestructura.

### 8.3. Ransomware

1. Aislar el servidor y las credenciales comprometidas.
2. No borrar backups ni pagar rescate.
3. Usar la copia inmutable/offsite más reciente no comprometida.
4. Rotar todos los secretos y revisar accesos (ver `runbook-rotacion-secretos.md`).
5. Restaurar en un entorno limpio; no reutilizar el host comprometido sin forense.
6. Documentar el incidente y notificar según la política de seguridad.

### 8.4. Pérdida del key ring

- Sin key ring, las cookies existentes no se pueden descifrar; los usuarios deben reautenticarse.
- Restaurar la copia más reciente reduce la interrupción.
- Si el key ring se comprometió, no restaurar la copia comprometida: generar uno nuevo y aceptar el re-login (ver `runbook-rotacion-secretos.md`).

---

## 9. Roles y responsabilidades

| Actividad | Responsable | Suplente |
|---|---|---|
| Configurar jobs y retención | DBA | Infraestructura |
| Verificar backups diarios | DBA / guardia | Infraestructura |
| Simulacro mensual | DBA | Release Manager |
| Aprobar restore en producción | Release Manager + Product Owner | Seguridad |
| Custodiar key ring y secretos | Seguridad | DBA |
| Prueba de aplicación post-restore | QA / Desarrollo | Product Owner |

Completar nombres y contactos en `runbook-despliegue.md`, sección 11. Sin responsables, el go-live es **no-go**.

---

## 10. Registro de backups y simulacros

| Fecha | Tipo | Archivo / ubicación | Verificado | Restore probado | Duración | Responsable | Observaciones |
|---|---|---|---|---|---|---|---|
| | | | | | | | |
| | | | | | | | |
| | | | | | | | |

---

## 11. Referencias

- `Script SQL/base_datos.sql` — esquema; no usar sobre una base existente.
- `Script SQL/rls_multitenancy.sql` — logins, roles y política RLS.
- `Script SQL/fks_compuestas.sql` — FKs compuestas.
- `Script SQL/sp_labores.sql` — procedimiento de labores.
- `AgroForm.Web/Program.cs` — DataProtection y rutas de logs.
- `runbook-despliegue.md` — despliegue y rollback.
- `runbook-rotacion-secretos.md` — rotación y purga.
- `observabilidad.md` — alertas de backup y disco.
