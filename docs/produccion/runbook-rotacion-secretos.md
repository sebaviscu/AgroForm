# Runbook de rotación de secretos — AgroForm

- **Objetivo:** rotar credenciales sin filtrar valores, reducir el impacto de una filtración y sacar secretos del historial de Git.
- **Audiencia:** Seguridad, DBA, Infraestructura/SRE y Release Manager.
- **Alcance:** credenciales de SQL de aplicación y sistema, Copernicus, API key de automatización, key ring de DataProtection, certificado TLS y credenciales de despliegue.
- **Documentos relacionados:** [Despliegue](runbook-despliegue.md), [Backup y restore](runbook-backup-restore.md), [Observabilidad](observabilidad.md), [UAT y go-live](uat-go-live.md).

> **Nota (22/12/2026):** los `AgroForm.Web/appsettings*.json` reales están **ignorados por Git** y pueden contener la configuración/credenciales locales del entorno. La única plantilla versionada es `AgroForm.Web/appsettings.example.json`, sin secretos reales. Las variables de entorno/bóveda siguen siendo válidas y tienen precedencia; nunca commitear ni publicar los appsettings reales.

> **Regla:** primero se rota, después se purga. Si un secreto estuvo en el historial, se considera comprometido aunque ya no esté en el árbol actual. Purgar Git sin rotar no elimina el riesgo.

---

## 1. Inventario de secretos

| Secreto | Tipo | Consumidor | Dónde se configura | Rotación propuesta | Impacto si se filtra |
|---|---|---|---|---|---|
| `ConnectionStrings:SQL` (usuario `agroform_app`) | Password de login SQL | Aplicación web | `ConnectionStrings__SQL` en bóveda/variables de entorno | 90 días o ante sospecha | Acceso de lectura/escritura a datos de todas las licencias permitidas por RLS; RLS limita por sesión, pero el login es la credencial base. |
| `ConnectionStrings:SQLSystem` (usuario `agroform_system`) | Password de login SQL de sistema | `TenantSessionContextInterceptor` en scopes de sistema | `ConnectionStrings__SQLSystem` | 90 días, cambio de personal o sospecha | Acceso cross-license; es la credencial más crítica. |
| `Copernicus:ClientId` | Identificador OAuth | `SateliteService` | `Copernicus__ClientId` | Cuando cambie el cliente o proveedor | No es secreto por sí solo, pero se usa con el secret. |
| `Copernicus:ClientSecret` | Secret OAuth | `SateliteService` | `Copernicus__ClientSecret` | 180 días o ante sospecha | Consumo no autorizado de Copernicus; costo/cuota y datos satelitales. |
| `Automation:ApiKey` | API key global para endpoints de sistema | `/api/automation/*` (dólar, lluvia global, resumen). Ya no se usa en `/satelite/*` | `Automation__ApiKey` | 90 días o ante sospecha | Jobs globales; no da acceso a la UI ni a datos satelitales por licencia. |
| API keys por licencia (`dbo.ApiKeysLicencia`) | Hash SHA-256; prefijo público + secreto CSPRNG | `/satelite/pendientes`, `/satelite/api/actualizar/{idLote}` | Se administran por `/ApiKey/*` (SuperAdmin), no por `appsettings` | Según política o sospecha; rotación inmediata desde `/ApiKey/Rotar` | Acceso satelital a una única licencia; la clave en claro se muestra una vez y no se loguea. |
| `Email:ResendKey` | API key de Resend (contraseña SMTP) | `EmailService` (registro/activación y futuros mails) | `Email__ResendKey` en bóveda/variables de entorno | 180 días o ante sospecha | Envío de correos desde el dominio verificado; no da acceso a datos de la aplicación. |
| `OpenMeteo:ApiKey` (futuro) | API key de Open-Meteo pago | `OpenMeteoService` (lluvia automática/pronóstico) | `OpenMeteo__ApiKey` en bóveda/variables de entorno cuando se contrate plan comercial | 180 días o ante sospecha | Consumo no autorizado del plan pago/cuota; en el MVP free no hay API key configurada. |
| Key ring de DataProtection | Claves criptográficas | Cookies de autenticación, antiforgery y sesión | `DataProtection__KeysPath` | Automática cada 90 días; emergencia ante compromiso | Suplantación de cookies/sesiones si se obtiene el key ring; no descifra la base. |
| Certificado TLS | Clave privada + certificado | HTTPS del sitio | Binding del host / almacén | 90 días–1 año según CA | Interceptación de tráfico y robo de sesiones. |
| Credenciales de despliegue (Web Deploy/FTP/panel) | Usuario/password o token | Operador de release | Perfil local / panel del hosting | 90 días o cambio de personal | Publicación de código malicioso o acceso al hosting. |
| Credenciales de backup / storage | Clave de acceso | DBA/Scheduler | Bóveda del storage | 90 días | Acceso a backups con datos y hashes. |
| Hash demo de `insert.sql` | Hash legacy de administrador | Ninguno en producción | `Script SQL/insert.sql` | No usar; eliminar del flujo | Si se usó, la contraseña demo debe considerarse comprometida. |

El envío de mails usa Resend por SMTP (`smtp.resend.com:587`, usuario `resend`). `Email:ResendKey` y `Email:FromAddress` se configuran por user-secrets en Development y por variables de entorno en producción; no van en `appsettings*.json`. En Development `Email:OmitirEnvios=true` evita abrir SMTP y audita los mails como `Omitido`. El dominio de envío y la API key de Resend quedan pendientes de alta; al configurarlos, verificar SPF/DKIM del dominio y cargar el secreto en la bóveda.

> **Open-Meteo en el MVP:** la lluvia automática usa el tier gratuito (`api.open-meteo.com`, sin API key; requiere atribución CC BY 4.0 en la UI). No hay secreto que rotar hoy. Si se migra a plan comercial, configurar `OpenMeteo__ApiKey` como secreto de entorno/bóveda (nunca en `appsettings*.json`), cambiar el endpoint al cliente pago y rotar con la misma ventana que `Automation:ApiKey`.

### 1.1. Reglas de custodia

- Un secreto por ambiente; nunca reutilizar producción en staging.
- Un secreto por consumidor cuando sea posible; `Automation:ApiKey` es compartida por diseño y eso limita la rotación (ver 4.2).
- Guardar en bóveda con auditoría de lectura; no en variables de usuario de una persona.
- No imprimir valores en consola, tickets, capturas, logs ni chats.
- No commitear `appsettings` con secretos, `keys/`, `.pubxml`, `.env` ni archivos de backup.
- Mantener un registro de fecha de rotación y próximo vencimiento, sin el valor.

---

## 2. Preparación común

Antes de rotar:

1. Confirmar el inventario y el alcance (¿se rota un secreto o todos?).
2. Identificar todas las instancias/consumidores que usan el secreto.
3. Verificar que hay una ventana o una estrategia de rolling restart.
4. Tomar backup de la configuración actual (sin imprimir valores) y del key ring si aplica.
5. Preparar el rollback: la credencial anterior debe seguir disponible durante la verificación, salvo que esté comprometida.
6. Avisar a soporte y a los dueños de jobs.
7. Registrar en el ticket: fecha, operador, secreto (sin valor), motivo, ventana y verificación.

### 2.1. Patrón sin downtime

Para SQL y para secretos que se leen al iniciar:

1. Crear la **credencial nueva** con los mismos permisos (nuevo login o nuevo secret), sin deshabilitar la anterior.
2. Actualizar la configuración de **una instancia**.
3. Reciclar/reiniciar esa instancia y sacarla del balanceo si es posible.
4. Verificar salud, login y operación.
5. Repetir en las demás instancias.
6. Cuando todas usan la nueva, deshabilitar la anterior.
7. Esperar la ventana de gracia y eliminarla.

Esto requiere **dos o más instancias** y un balanceador que permita drenar. Con una sola instancia, la rotación implica un reinicio y una interrupción breve; planificá ventana de mantenimiento. No prometas cero downtime en una arquitectura de una sola instancia.

---

## 3. Rotación de logins SQL

### 3.1. `agroform_app` (aplicación)

**Por qué crear un login nuevo y no solo cambiar el password:** `ALTER LOGIN ... WITH PASSWORD` invalida la contraseña anterior de inmediato; las conexiones nuevas fallan hasta que la aplicación se reinicie con la nueva. Con un login nuevo, la credencial anterior sigue funcionando durante la transición y el rollback es simple.

#### Paso 1: crear el login nuevo

En `master`, con una cuenta administradora:

```sql
CREATE LOGIN [agroform_app_202612]
WITH PASSWORD = N'<password-fuerte>',
     CHECK_POLICY = ON,
     CHECK_EXPIRATION = OFF;
```

En `AgroForm`:

```sql
USE AgroForm;
CREATE USER [agroform_app_202612] FOR LOGIN [agroform_app_202612];
ALTER ROLE agroform_app_role ADD MEMBER [agroform_app_202612];
```

No hacen falta grants directos: el rol ya tiene `SELECT, INSERT, UPDATE, DELETE` y `EXECUTE` sobre `dbo`. Verificar:

```sql
SELECT
    IS_ROLEMEMBER(N'agroform_app_role', N'agroform_app_202612') AS TieneRol,
    IS_ROLEMEMBER(N'db_owner', N'agroform_app_202612') AS EsDbOwner; -- 1, 0
```

#### Paso 2: actualizar la cadena

Actualizar `ConnectionStrings__SQL` en la bóveda/variables de entorno con `User Id=agroform_app_202612` y la nueva contraseña. No tocar `SQLSystem`.

#### Paso 3: rolling restart

- **Multi-instancia:** actualizar una instancia, reiniciar/drenar, verificar, repetir.
- **Una instancia:** actualizar y reiniciar en ventana; la interrupción es breve pero real.

#### Paso 4: verificar

- `/health` 200 (liveness).
- Login de SuperAdmin y de una licencia.
- Una consulta real a la base (dashboard o listado).
- En SQL, como el login nuevo:

```sql
EXEC sys.sp_set_session_context @key = N'IdLicencia', @value = 1, @read_only = 0;
SELECT COUNT(*) FROM dbo.Campos;
```

- Revisar logs: sin errores de login SQL (`Login failed for user`).
- Confirmar que el login nuevo aparece en `sys.dm_exec_sessions` durante la operación (opcional, DBA).

#### Paso 5: deshabilitar y eliminar el login anterior

Después de la ventana de gracia (propuesta: 24–72 horas):

```sql
ALTER LOGIN [agroform_app] DISABLE;
```

Después de 7 días sin incidentes:

```sql
DROP USER [agroform_app];
DROP LOGIN [agroform_app];
```

Antes de eliminarlo, confirmar que ningún job, monitor o script externo lo usa.

#### Rollback

- Revertir `ConnectionStrings__SQL` al login anterior y reiniciar.
- Si el login anterior se deshabilitó, reactivarlo (`ALTER LOGIN ... ENABLE`) y usarlo solo durante el incidente.
- No borrar el login anterior hasta que la nueva credencial esté estable.

### 3.2. `agroform_system` (scope de sistema)

Es la credencial de mayor privilegio. Rotarla con más cuidado y, si es posible, en una ventana separada.

#### Paso 1: crear el login nuevo

```sql
-- master
CREATE LOGIN [agroform_system_202612]
WITH PASSWORD = N'<password-fuerte>',
     CHECK_POLICY = ON,
     CHECK_EXPIRATION = OFF;

-- AgroForm
USE AgroForm;
CREATE USER [agroform_system_202612] FOR LOGIN [agroform_system_202612];
ALTER ROLE agroform_system_role ADD MEMBER [agroform_system_202612];
```

Verificar:

```sql
SELECT
    IS_ROLEMEMBER(N'agroform_system_role', N'agroform_system_202612') AS TieneRol,
    IS_ROLEMEMBER(N'db_owner', N'agroform_system_202612') AS EsDbOwner; -- 1, 0
```

El login de sistema **no** debe ser `sysadmin` ni `db_owner`; el rol `agroform_system_role` es el que habilita el bypass de RLS en las funciones. El nombre del login nuevo no importa para la política: lo que se verifica es la pertenencia al rol (o el nombre histórico `agroform_system`).

#### Paso 2: actualizar `SQLSystem`

Actualizar `ConnectionStrings__SQLSystem` con el nuevo usuario. No cambiar `SQL`.

#### Paso 3: rolling restart y verificación

- El interceptor cambia la conexión a `SQLSystem` solo dentro de `BeginSystemScope`; probar login (que abre scope de sistema), consola de administración y un job satelital.
- Verificar que el login de aplicación siga funcionando y que RLS no se haya desactivado.
- Revisar logs de `Login failed` y de `TenantViolationException`.

#### Paso 4: deshabilitar y eliminar el anterior

Mismo procedimiento que 3.1, con ventana de gracia mayor (72 horas) por el impacto cross-license.

#### Rollback

Revertir `ConnectionStrings__SQLSystem`, reiniciar y reactivar el login anterior si fue deshabilitado. Si el login de sistema está comprometido, no esperes la ventana de gracia: deshabilitalo y aceptá el riesgo de que los scopes de sistema fallen hasta completar la rotación.

### 3.3. Caso especial: cambio de contraseña sin crear login

Solo si no se puede crear un login nuevo:

```sql
ALTER LOGIN [agroform_app] WITH PASSWORD = N'<password-fuerte>';
```

Consecuencias:

- La contraseña anterior deja de funcionar para conexiones nuevas.
- Las conexiones pooled existentes pueden seguir abiertas hasta que se cierren.
- Hay que actualizar la configuración y reiniciar lo antes posible.
- No es un procedimiento sin downtime en una sola instancia.

Registrar la excepción y el motivo.

---

## 4. Rotación de secretos de aplicación

### 4.1. Copernicus

1. En Copernicus Data Space Ecosystem, crear un **nuevo client secret** para el cliente usado por AgroForm. Si el proveedor permite varios secrets, mantener el anterior activo durante la transición.
2. Actualizar `Copernicus__ClientSecret` (y `Copernicus__ClientId` si cambió el cliente) en la bóveda/variables.
3. Reiniciar/reciclar la aplicación.
4. Verificar:

```powershell
$sat = Invoke-RestMethod "https://<host>/satelite/health"
$sat | ConvertTo-Json
```

Esperado: `status: "healthy"` y `copernicusConnected: true`. Recordá que el endpoint devuelve HTTP 200 incluso cuando el estado es `unhealthy`; mirá el cuerpo.

5. Probar un tile autenticado y, si aplica, una actualización de índices en un lote de staging.
6. Revocar el secret anterior en el proveedor.
7. Revisar logs de `HealthCheck` y `GetAccessToken`.

Rollback: mantener el secret anterior activo hasta la verificación; si falla, revertir la variable y reiniciar. Si el secret anterior ya se revocó, crear otro nuevo.

### 4.2. `Automation:ApiKey`

El código compara la key recibida en el header `x-api-key` contra un único valor de configuración. **No soporta dos keys simultáneas.** Esto condiciona la rotación.

#### Opción A: ventana de mantenimiento (recomendada para una sola instancia)

1. Generar una key nueva con un CSPRNG (32+ bytes, base64url o hexadecimal). No usar frases humanas.
2. Actualizar `Automation__ApiKey` en la aplicación.
3. Actualizar todos los consumidores (Activepieces) en la misma ventana.
4. Reiniciar la aplicación.
5. Verificar:

```powershell
Invoke-RestMethod -Method Post `
  -Uri "https://<host>/api/automation/dolar/actualizar" `
  -Headers @{ "x-api-key" = $env:AUTOMATION_API_KEY }
```

6. Verificar que la key anterior devuelve 401.
7. Registrar la fecha y el próximo vencimiento.

Durante la ventana, los jobs pueden fallar con 401. Coordinar reintentos y no dejar la key vieja “por si acaso”.

#### Opción B: gateway con doble key (si se exige cero downtime)

Si hay un API gateway/reverse proxy delante:

1. Configurar el gateway para aceptar la key vieja y la nueva.
2. Inyectar al backend solo la key nueva en `x-api-key`.
3. Actualizar los consumidores gradualmente.
4. Cuando todos usan la nueva, retirar la vieja del gateway.

Esto requiere configuración de infraestructura, no un cambio de código. Si no hay gateway, no prometas cero downtime para esta rotación.

#### Rollback

Revertir `Automation__ApiKey` y reiniciar; la key anterior vuelve a funcionar. Si la key se filtró, no la reutilices: generá otra y actualizá los consumidores.

### 4.2.1. API keys por licencia (satélite)

Las claves de `/satelite/*` viven en `dbo.ApiKeysLicencia` (hash SHA-256, prefijo público, estado, expiración, último uso y contador). No están en configuración y no se pueden recuperar en claro.

1. Crear la clave con sesión SuperAdmin (endpoint API-only, requiere cookie y token CSRF): `POST /ApiKey/Crear` (`idLicencia`, `nombre`, `fechaExpiracion` opcional). Copiar `object.apiKey` de la respuesta y guardarla en el gestor de secretos de Activepieces; no se vuelve a mostrar. No se puede crear una clave para una licencia inactiva o con prueba vencida.
2. Para rotar: `POST /ApiKey/Rotar` con `{ "id": <id> }`. La respuesta trae la nueva clave y la anterior queda revocada en la misma transacción (no hay doble vigencia). No se rotan claves revocadas ni expiradas: en esos casos hay que crear una nueva. Actualizar la credencial del consumidor de inmediato.
3. Para revocar sin reemplazo: `POST /ApiKey/Revocar` con `{ "id": <id>, "motivo": "<texto>" }`. Es idempotente.
4. Auditar con `GET /ApiKey/Listar?idLicencia=<id>`: devuelve prefijo, estado, fechas y usos, nunca la clave ni el hash. Los logs de `ApiKeyService` sólo registran prefijo e `IdLicencia`.
5. Si el prefijo público se filtró pero el secreto no, la clave sigue siendo válida; rotarla igualmente si hay sospecha. La clave no debe ir por query string, sólo en el header `x-api-key`.

### 4.3. Key ring de DataProtection

El código configura:

```csharp
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(keysPath))
    .SetApplicationName("AgroForm")
    .SetDefaultKeyLifetime(TimeSpan.FromDays(90));
```

Consecuencias:

- Cada 90 días se genera una clave nueva automáticamente; las anteriores se conservan mientras sean necesarias para descifrar cookies existentes, sujeto a la política de retención de DataProtection.
- El key ring se guarda como archivos XML en `DataProtection__KeysPath`. El código **no configura cifrado explícito** del key ring; tratalo como secreto y restringí el ACL.
- Si el directorio no es escribible, el arranque puede registrar `ERROR EN LA KEY` y quedar con claves efímeras. Es un incidente de autenticación.

#### Rotación de emergencia (compromiso del key ring)

1. Declarar incidente y avisar a usuarios: van a tener que volver a iniciar sesión.
2. Detener **todas** las instancias de la aplicación.
3. Hacer una copia forense del key ring actual en un almacén seguro (no lo borres antes de investigar).
4. Mover el key ring actual fuera del path activo o crear un directorio nuevo.
5. Configurar `DataProtection__KeysPath` al directorio nuevo (o dejar el path y vaciarlo, según el procedimiento aprobado).
6. Iniciar todas las instancias.
7. Verificar que se generó una clave nueva:

```powershell
Get-ChildItem "D:\AgroForm\keys" | Select-Object Name, LastWriteTime
```

8. Probar login y un POST con antiforgery.
9. Confirmar que las cookies viejas ya no son válidas (comportamiento esperado).
10. Custodiar la copia forense; no restaurarla en producción salvo que Seguridad lo autorice.

#### Rotación programada

No requiere acción manual: la clave nueva se genera sola. Lo que sí hay que hacer:

- Monitorear que el key ring se escriba y se respalde.
- Revisar que no haya claves vencidas o errores de escritura.
- Incluir el key ring en el backup diario.
- Si hay varias instancias, todas deben compartir el mismo path y la misma aplicación (`AgroForm`).

#### Rollback

Si la rotación de emergencia rompe la autenticación y no se puede esperar, restaurar el key ring anterior **solo si Seguridad confirma que no está comprometido**. Si está comprometido, no hay rollback seguro: se corrige hacia adelante con un key ring nuevo y re-login.

### 4.4. Certificado TLS

1. Renovar el certificado con la CA o el hosting.
2. Instalar la cadena completa en el servidor.
3. Actualizar el binding HTTPS.
4. Verificar:

```powershell
curl.exe -I https://<host>/
```

- Certificado válido, sin errores de cadena.
- Redirección HTTP→HTTPS.
- HSTS presente en producción.

5. Retirar el certificado anterior después de la ventana de gracia.
6. Monitorear el vencimiento con al menos 30 días de anticipación.

### 4.5. Credenciales de despliegue

- Rotar en el panel del hosting/Web Deploy/FTP.
- Actualizar el perfil local (`*.pubxml`) o el gestor de secretos del operador.
- No commitear el perfil con contraseña.
- Verificar que el usuario anterior ya no puede publicar.
- Si el perfil estuvo en Git, purgar el historial (sección 6).

---

## 5. Verificación posterior a cualquier rotación

| Verificación | Comando / acción | Esperado |
|---|---|---|
| Arranque | Reiniciar y revisar logs | Sin `Fatal`, sin `Login failed`, sin `ERROR EN LA KEY` |
| Liveness | `GET /health` | 200, `Healthy` |
| Login | SuperAdmin y usuario de licencia | Redirección correcta, sin 500 |
| Base | Dashboard/listado o `SELECT 1` con el login nuevo | Sin error de conexión |
| RLS | `sp_set_session_context` + `SELECT` con `agroform_app` | Solo la licencia activa; sin contexto, 0 |
| Scope de sistema | Login/consola admin | Funciona con `agroform_system` nuevo |
| Satélite | `GET /satelite/health` | `status: healthy` (si está configurado) |
| Automatización | `POST` con la key nueva | 200; la vieja, 401 |
| Jobs | Ejecutar un job de prueba | Sin 401/500 |
| Logs | Buscar errores de auth/SQL/RLS | Sin patrones nuevos |
| Credencial vieja | Probar conexión/API | Debe fallar después de la ventana |

Registrar la evidencia en el ticket sin incluir valores de secretos.

---

## 6. Purga del historial de Git

### 6.1. Cuándo hacerla

- Después de rotar **todos** los secretos que estuvieron expuestos.
- Con el repositorio congelado (sin pushes) y coordinación con todos los colaboradores.
- Con backup/mirror del repositorio y aprobación de Seguridad.
- Si el repositorio es público, asumir que los secretos ya fueron copiados; la purga reduce la exposición, no la elimina.

### 6.2. Qué purgar

Revisar el historial de:

- `AgroForm.Web/appsettings.json`
- `AgroForm.Web/appsettings.Development.json`
- `AgroForm.Web/appsettings.Production.json`
- `AgroForm.Web/keys/`
- Cualquier `.env`, `*.pubxml`, `*.publishsettings`, archivo de backup o script con credenciales.
- `Script SQL/insert.sql` si contiene un hash demo que se usó en algún ambiente real.

No imprimir los valores durante la investigación. Usar `gitleaks` o una herramienta de escaneo que reporte ubicaciones, no secretos completos.

### 6.3. Herramientas

- `git filter-repo` (recomendado; más rápido y seguro que `filter-branch`).
- BFG Repo-Cleaner (alternativa).
- `gitleaks` para verificar antes y después.

Instalación de `git filter-repo` (ejemplo):

```powershell
py -m pip install --user git-filter-repo
```

Verificar:

```powershell
git filter-repo --version
```

### 6.4. Procedimiento con `git filter-repo`

#### Paso 1: espejo de seguridad

```powershell
git clone --mirror https://github.com/<org>/<repo>.git agroform-mirror.git
Copy-Item -Recurse agroform-mirror.git "agroform-mirror-backup-$(Get-Date -Format 'yyyyMMddHHmm')"
```

El espejo contiene todo el historial, incluidas las ramas y tags. Guardalo en un lugar seguro y restringido.

#### Paso 2: lista de reemplazos

Crear un archivo temporal `replacements.txt` **fuera del repositorio**, con una línea por secreto. Formato literal:

```text
literal:<valor-viejo-1>==>***REMOVED***
literal:<valor-viejo-2>==>***REMOVED***
```

- No commitear este archivo.
- No imprimirlo.
- Borrarlo de forma segura al terminar.
- Si no conocés todos los valores, usar `--invert-paths` para eliminar archivos completos (por ejemplo, `keys/`) y revisar el resto con `gitleaks`.

#### Paso 3: reescribir el espejo

```powershell
Set-Location .\agroform-mirror.git
git filter-repo --replace-text ..\replacements.txt --force
```

Si además hay que eliminar un directorio de claves:

```powershell
git filter-repo --path AgroForm.Web/keys --invert-paths --force
```

`--force` es necesario porque el espejo no es un clon de trabajo normal. No lo ejecutes sobre el repositorio de trabajo del día a día.

#### Paso 4: publicar el historial reescrito

```powershell
git push --force --all
git push --force --tags
```

- Coordinar previamente: los colaboradores deben **re-clonar**, no hacer `pull`.
- Si hay branch protection, desactivarla temporalmente o usar el procedimiento del proveedor.
- Los pull requests abiertos pueden quedar inutilizables; avisar y recrearlos.
- Los forks y clones externos conservan el historial viejo; hay que eliminarlos o pedir su actualización.

#### Paso 5: limpiar objetos locales del espejo

```powershell
git reflog expire --expire=now --all
git gc --prune=now --aggressive
```

Esto limpia el espejo local, no necesariamente los objetos del proveedor remoto.

#### Paso 6: verificar

```powershell
# Escaneo del árbol actual (sin historial)
gitleaks detect --source . --no-git --verbose

# Escaneo de todo el historial
gitleaks detect --source . --log-opts="--all" --verbose
```

También:

- Clonar el repositorio desde cero en un directorio limpio y ejecutar `gitleaks`.
- Revisar que las ramas y tags apunten al historial reescrito.
- Verificar que el CI (`.github/workflows/ci.yml`) siga funcionando; el job `secret-scan` usa `gitleaks`.
- Revisar GitHub Actions secrets, deploy keys, webhooks y tokens de integración; rotarlos si pudieron estar expuestos.

### 6.5. Limitaciones de la purga

- GitHub puede conservar objetos inalcanzables por un tiempo; abrir un ticket de soporte para que los purge, o eliminar/recrear el repositorio si la exposición es grave.
- Los forks, espejos y clones de colaboradores siguen teniendo el historial viejo. Hay que eliminarlos o re-clonar.
- Los cachés de GitHub, los PR y los artefactos pueden contener los valores.
- Si el repositorio fue público, la filtración es irreversible: la única mitigación real es la rotación.
- La purga no reemplaza la rotación ni el análisis de acceso.

### 6.6. Evidencia de la purga

| Campo | Valor |
|---|---|
| Fecha | |
| Responsable | |
| Repositorio / URL | |
| Secretos rotados antes de purgar | |
| Herramienta usada | |
| Commit de la reescritura | |
| `gitleaks` árbol actual | OK / hallazgos |
| `gitleaks` historial | OK / hallazgos |
| Colaboradores re-clonados | Sí / no |
| Ticket de soporte del proveedor | |
| Observaciones | |

---

## 7. Calendario y registro

| Secreto | Última rotación | Próxima rotación | Responsable | Ticket | Verificación |
|---|---|---|---|---|---|
| `agroform_app` | | | | | |
| `agroform_system` | | | | | |
| `Copernicus:ClientSecret` | | | | | |
| `Automation:ApiKey` | | | | | |
| Key ring DataProtection | | | | | |
| Certificado TLS | | | | | |
| Credenciales de despliegue | | | | | |

Registrar **sin valores**. Si un secreto se filtró, anotar la fecha del incidente y la fecha de rotación, no el secreto.

---

## 8. Rollback por tipo de secreto

| Secreto | Rollback seguro | Límite |
|---|---|---|
| `agroform_app` | Revertir cadena al login anterior y reiniciar; reactivar login si se deshabilitó | Solo si el login anterior sigue existiendo y no está comprometido |
| `agroform_system` | Revertir `SQLSystem`, reiniciar, reactivar login | El login anterior tiene privilegio cross-license; si se comprometió, no reutilizar |
| Copernicus | Revertir `ClientSecret` y reiniciar; el secret anterior sigue activo hasta revocarlo | Si se revocó, generar uno nuevo |
| Automation | Revertir `Automation__ApiKey` y reiniciar | La key anterior vuelve a funcionar; si se filtró, no reutilizar |
| DataProtection | Restaurar key ring anterior solo si no está comprometido | Si está comprometido, no hay rollback seguro |
| TLS | Reinstalar certificado anterior y actualizar binding | Monitorear revocación/expiración |

---

## 9. Roles y contactos

| Actividad | Responsable | Suplente |
|---|---|---|
| Aprobar rotación y ventana | Seguridad + Release Manager | Product Owner |
| Crear logins/roles SQL | DBA | Infraestructura |
| Actualizar bóveda/variables | Infraestructura | Seguridad |
| Desplegar y reiniciar | Infraestructura/SRE | Desarrollo on-call |
| Verificar aplicación | QA / Desarrollo | Product Owner |
| Purga de Git | Seguridad | Desarrollo senior |

Completar nombres y contactos en `runbook-despliegue.md`, sección 11.

---

## 10. Referencias

- `AgroForm.Web/Program.cs` — lectura de `ConnectionStrings:SQL`, `SQLSystem`, DataProtection y Copernicus.
- `AgroForm.Data/Security/TenantSessionContextInterceptor.cs` — uso de `SQLSystem` en scopes de sistema.
- `Script SQL/rls_multitenancy.sql` — logins, roles, grants y funciones RLS.
- `AgroForm.Web/Controllers/AutomationController.cs` — validación de `Automation:ApiKey`.
- `AgroForm.Web/Controllers/SateliteController.cs` — API key y rate limit.
- `.github/workflows/ci.yml` — `gitleaks` en CI.
- `runbook-despliegue.md`, `runbook-backup-restore.md`, `observabilidad.md`.
