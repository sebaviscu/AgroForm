# Implementación: registro automático de lluvia por campo

- **Fecha:** diciembre 2026
- **Estado:** implementado y verificado (MVP)
- **Plan de referencia:** [`plans/plan-lluvia-automatica-2026-12.md`](../../plans/plan-lluvia-automatica-2026-12.md)
- **Alcance:** `AgroForm.Model`, `AgroForm.Data`, `AgroForm.Business`, `AgroForm.Web`, `Script SQL/` y tests unitarios, de integración y JS/E2E.

## 1. Resumen funcional

Todos los días un job consulta Open-Meteo para cada `Campo` con `Latitud`/`Longitud` y registra en `RegistrosClima` la lluvia diaria por campo en hora Argentina (`America/Argentina/Buenos_Aires`). Los registros automáticos:

- Se guardan con `Origen = Automatico`, `Fuente = "Open-Meteo"`, `ClaveExterna = "openmeteo:{IdCampo}:{yyyy-MM-dd}"` y `Confirmado = false`.
- Se vinculan a la campaña de la licencia cuyo rango contiene la fecha; si no existe campaña, se guardan igual con `IdCampania = null`.
- Nunca pisan un registro manual del mismo campo/día; un alta/edición manual convierte el automático a manual sin duplicar filas.
- Generan **un único aviso agrupado por licencia, día y administrador**, aunque llueva en varios campos. El aviso abre un **mini modal** con la lista de campo, fecha, mm editable y checkbox de granizo, donde se pueden aceptar los datos, corregirlos y confirmar si hubo granizo.
- El job respeta los registros confirmados por el usuario (`Confirmado = true`): no los modifica ni elimina.

## 2. Decisiones de diseño

| Tema | Implementación |
|---|---|
| Fuente | Open-Meteo free (`api.open-meteo.com`), sin API key para el MVP. |
| Granularidad | Campo + día local; no por lote. |
| Umbral | Lluvia cruda `>= 0,1 mm`; redondeo a 1 decimal recién en el job, con tope `999,9 mm`. |
| Manual vs automático | El manual pisa al automático del mismo campo y fecha; se convierte la fila automática existente a manual (mismo `Id`) para evitar doble conteo. |
| Campaña | `RegistrosClima.IdCampania` pasó a nullable; `RegistroClima` dejó de implementar `IEntityBaseWithCampania`. |
| Avisos | `Notificacion : EntityBaseWithLicencia`, una fila por licencia/usuario/día (índice único por licencia, usuario, tipo y fecha). |
| Granizo | Solo lo confirma el usuario desde el modal (crea `RegistroClima` `Granizo` con mm 0 y `Origen = Manual`). |
| Automatización | Endpoint existente `POST /api/automation/lluvia/consultar` con header `x-api-key` (`Automation:ApiKey`), pensado para n8n/Activepieces. |

## 3. Modelo y base de datos

### 3.1 `RegistroClima` / `RegistrosClima`

Nuevas columnas (además de `IdCampania` nullable):

| Columna | Tipo | Uso |
|---|---|---|
| `Origen` | `TINYINT NOT NULL DEFAULT 0` | `0 = Manual`, `1 = Automatico`. |
| `Fuente` | `NVARCHAR(50) NULL` | `"Open-Meteo"` en automáticos; `NULL` en manuales. |
| `ClaveExterna` | `NVARCHAR(100) NULL` | Idempotencia del job; `NULL` en manuales. |
| `Confirmado` | `BIT NOT NULL DEFAULT 0` | El usuario aceptó/modificó el dato desde el aviso; el job no lo pisa. |

Índices: `UX_RegistrosClima_ClaveExterna` (único filtrado `WHERE ClaveExterna IS NOT NULL`), `IX_RegistrosClima_IdCampo_Fecha` y el preexistente `IX_RegistrosClima_IdLicencia`.

### 3.2 `Notificacion` / `Notificaciones`

Tabla multi-tenant estricta (`EntityBaseWithLicencia` / `ITenantEntity`):

- `Id`, `IdLicencia` (FK `Licencias`, cascade), `IdUsuario` (FK `Usuarios`, no action), `Tipo` (`TipoNotificacion.LluviaAutomatica = 1`), `FechaReferencia` (día de la lluvia), `Mensaje` (`NVARCHAR(500) NULL`), `Leida`, `FechaLeida` y auditoría estándar.
- Índices: `IX_Notificaciones_IdLicencia`, `IX_Notificaciones_IdUsuario_Leida`, `UX_Notificaciones_IdLicencia_IdUsuario_Tipo_FechaReferencia` (único).

### 3.3 Scripts SQL y RLS

Se mantiene el esquema manual (sin migraciones EF):

- `Script SQL/base_datos.sql`: columnas nuevas, `IdCampania` nullable y `CREATE TABLE Notificaciones`.
- `Script SQL/migracion_2026_12.sql`: sección 5 idempotente para bases existentes (`ALTER COLUMN IdCampania INT NULL`, altas de columnas con defaults y creación de `Notificaciones`); validada también partiendo de un esquema previo.
- `Script SQL/IX_indices.sql`: índices únicos filtrados y de lookup.
- `Script SQL/rls_multitenancy.sql`: `Notificaciones` agregada a `TenantPolicy` con `fn_TenantStrictPredicate(IdLicencia)` para lectura y los tres `BLOCK` (`AFTER INSERT`, `AFTER UPDATE`, `BEFORE DELETE`).
- `fks_compuestas.sql` no requirió cambios; la FK compuesta `(IdCampania, IdLicencia)` de `RegistrosClima` sigue siendo válida con `IdCampania` nullable.
- No se ejecutó DDL sobre bases existentes durante la implementación; el despliegue debe aplicar los scripts con backup y autorización.

## 4. Integración Open-Meteo

- Cliente compartido `IOpenMeteoService` / `OpenMeteoService` (también reutilizado por `ReportService` para el pronóstico actual).
- Configuración no sensible en `AgroForm.Web/appsettings.json`:
  ```json
  "OpenMeteo": {
    "BaseUrl": "https://api.open-meteo.com",
    "Timezone": "America/Argentina/Buenos_Aires"
  }
  ```
- `ObtenerPrecipitacionDiariaAsync` consulta `v1/forecast` con `daily=precipitation_sum`, timezone configurable, `past_days` calculado y `forecast_days=1`.
- Valida coordenadas, rango y cota de 92 días inclusivos; devuelve valores **crudos** (sin redondear) para que el job aplique el umbral y el redondeo; respuestas con `daily.time`/`precipitation_sum` nulos, vacíos o desalineados se informan como `OPENMETEO_ERROR` (no como éxito vacío).
- Reintentos acotados (hasta 3 intentos) para HTTP 408/429/5xx y excepciones transitorias, respetando `Retry-After` acotado y cancelación del caller.
- **Licencia:** tier gratuito es para uso no comercial y los datos son CC BY 4.0; la UI muestra atribución `Datos de lluvia automática: Open-Meteo (CC BY 4.0)`. Antes de uso comercial hay que migrar a plan pago con API key (`OpenMeteo__ApiKey` / `customer-api.open-meteo.com`) o cambiar de proveedor; el cliente está abstraído.

## 5. Job de lluvia automática

`ILluviaAutomaticaService` / `LluviaAutomaticaService`:

- `ProcesarDiaAsync(fecha, idLicencia?, notificar = true)` y `ProcesarRangoAsync(desde, hasta, idLicencia?, notificar = false)`.
- Validaciones: solo días cerrados en hora Argentina, rango inclusivo máximo 92 días, `desde` no anterior a `hoy - 92`.
- Abre `ITenantScopeAccessor.BeginSystemScope("job lluvia automática")` de forma acotada al batch y asigna `IdLicencia` explícito en las altas; no usa `IgnoreQueryFilters`.
- Por campo con coordenadas:
  - Omite si existe lluvia manual ese campo/día (`OmitidosPorManual`).
  - Si existe automático: omite si `Confirmado`; si `mm < 0,1` y no confirmado lo elimina por corrección; si cambió el valor actualiza `Milimetros`; si `mm > 999,9` registra error y no toca.
  - Si no existe y `0,1 <= mm <= 999,9`: crea `RegistroClima` automático con campaña por fecha o `IdCampania = null`; si `mm < 0,1` cuenta `SinLluvia`.
  - Si la fecha no viene en la respuesta de Open-Meteo, **no** se asume 0: registra error y conserva el automático existente.
- Idempotencia por `ClaveExterna` y reintentos; guarda **por registro** (no un único `SaveAsync` de lote) de modo que una colisión concurrente del índice `UX_RegistrosClima_ClaveExterna` se loguea, se detacha la entidad `Added` y el job continúa con el resto de campos/fechas sin perder el lote ni devolver `DATABASE_ERROR`; un error de base no-unique sí se propaga a `DATABASE_ERROR`.
- Si `notificar = true`: por cada `(licencia, día)` con lluvia automática llama a `INotificacionService.CrearAvisosLluviaAsync` una sola vez; si falla un aviso, suma error y continúa.
- Resumen `ResumenLluviaAutomaticaDto` con contadores de procesados/creados/actualizados/eliminados/omitidos/sin lluvia/notificaciones/errores.

### Endpoint de automatización

`POST /api/automation/lluvia/consultar` (`AutomationController`, protegido con `Automation:ApiKey`, fail-closed y comparación en tiempo constante):

- Header `x-api-key` obligatorio; si la key configurada está vacía o no coincide → `401`.
- Sin parámetros: procesa **ayer** (hora Argentina), todas las licencias, `notificar = true`.
- `fecha=yyyy-MM-dd`: un día puntual (rechaza futuro); `notificar` default `true`.
- `desde=yyyy-MM-dd&hasta=yyyy-MM-dd`: rango (ambos obligatorios; máximo 92 días; rechaza futuro); `notificar` default `false`.
- `idLicencia` opcional para filtrar.
- Respuestas: `200 { ok, success, message, data: ResumenLluviaAutomaticaDto, date }`; `400` validación/parámetros; `500` error interno sin detalle técnico.
- No existe ya el constructor de compatibilidad con stub fail-open: el controller solo se construye con `ILluviaAutomaticaService` requerido.

Ejemplo n8n (cron diario 07:00 ART):

```powershell
curl.exe -X POST "https://<host>/api/automation/lluvia/consultar" `
  -H "x-api-key: $env:AUTOMATION_API_KEY"
```

## 6. Reglas manual vs automático en `RegistroClimaService`

- **Crear manual:** valida campo (`IdCampo > 0` y perteneciente a la licencia), fuerza en servidor `Origen = Manual`, `Fuente = null`, `ClaveExterna = null`, `Confirmado = true`, `IdCampania = campaña activa del contexto`; si es lluvia y existe un automático mismo campo/día, lo convierte a manual con los datos ingresados (sin insertar duplicado).
- **Editar:** valida campo y existencia; copia solo `Fecha`, `Milimetros`, `TipoClima`, `Observaciones`, `IdCampo`; fuerza `Origen = Manual`, `Fuente/ClaveExterna = null`, `Confirmado = true` y preserva `IdCampania`; si era automático queda convertido.
- **Eliminar:** captura licencia/fecha y sincroniza avisos.
- **Validaciones (`ValidateAsync`):** campo existente/propio; `Lluvia` con `Milimetros` en `[0,1; 999,9]`; `Granizo` con `Milimetros = 0`.
- **Consultas:** `GetByCampaniaAsync` incluye `IdCampania == null`; `GetRegistroClimasAsync` y `GetRegistroClimasHistoricoAsync` filtran por fecha/tipo/campo sin filtrar por campaña activa (incluyen lluvia fuera de campaña en gráficos/reportes). `ReportService` muestra/contabiliza lluvia automática sin campaña y granizo.

## 7. Avisos agrupados y mini modal

### Backend (`NotificacionService` / `NotificacionController`)

- `CrearAvisosLluviaAsync`: crea una notificación por administrador activo de la licencia (no Operador ni otras licencias), idempotente por día (actualiza mensaje si cambia la cantidad de campos, no resetea `Leida`), mensaje en es-AR singular/plural. El catch de `DbUpdateException` está acotado al índice único del grupo: en colisión concurrente revierte `Modified`, detacha `Added`/`Modified` y devuelve éxito sin propagar el error; cualquier otra violación de base devuelve `Failure` `DATABASE_ERROR`.
- `GetPendientesAsync`: avisos propios, no leídos, tipo `LluviaAutomatica`; calcula `CantidadCampos`; descarta/marca leídos los avisos sin registros automáticos.
- `GetAvisoLluviaAsync`: valida pertenencia (usuario + tenant + tipo) y devuelve items con `idRegistroClima`, campo, fecha, mm, `confirmado` y `huboGranizo` (existencia de `Granizo` del campo/fecha); si no hay items marca leído.
- `ConfirmarLluviaAsync`: valida todo antes de mutar (ítems exactos, mm `0,1..999,9`, sin duplicados), en un solo `SaveAsync`:
  - mm sin cambio → `Confirmado = true`, conserva `Automatico`/`Fuente`/`ClaveExterna`;
  - mm cambiado → `Confirmado = true`, pasa a `Manual`, limpia `Fuente/ClaveExterna`, conserva `IdCampania`;
  - granizo `true` → crea `Granizo` (mm 0, manual, confirmado) si no existe; `false` → elimina los `Granizo` del campo/fecha;
  - marca leídas las notificaciones pendientes del grupo/licencia/día/tipo.
- `MarcarLeidaAsync`: solo aviso propio y tipo lluvia.
- `SincronizarAvisosLluviaAsync`: mantiene avisos al crear/editar/borrar clima (count 0 → marca leídos; >0 → actualiza mensaje preservando `Leida`); nunca lanza al caller.
- `NotificacionController`: `[Authorize(AuthenticationSchemes = "AgroFormAuth")]`, `[ValidateAntiForgeryToken]` en POST y validación de rol fail-closed en las 4 acciones (solo `Administrador`/`SuperAdmin`; Operador/ausente/inválido → `403` JSON sin llamar al service). `NOT_FOUND` → 404, `DATABASE_ERROR` → 500, validación → 400.
  - `GET /Notificacion/GetPendientes` → `GenericResponse` con `listObject`.
  - `GET /Notificacion/GetAvisoLluvia/{id}` → `GenericResponse` con `object`.
  - `POST /Notificacion/ConfirmarLluvia` body `{ idNotificacion, items: [{ idRegistroClima, milimetros, huboGranizo }] }`.
  - `POST /Notificacion/MarcarLeida/{id}`.

### Frontend

- `Views/Shared/_Layout.cshtml`: campana `#btnNotificaciones` con badge `#notificacionesBadge`, desplegable `#notificacionesDropdown`/`#listaNotificaciones` y modal Bootstrap 5 `#modalAvisoLluvia` con tabla Campo/Fecha/Lluvia (mm)/¿Hubo granizo?, botones `Confirmar` y `Recordar más tarde`, y atribución Open-Meteo.
- `wwwroot/js/notificaciones-core.js`: helpers puros exportables (UMD + CommonJS) `normalizarMilimetros`, `validarItemsConfirmacion`, `construirPayloadConfirmacion`, `formatearFechaCorta`, `textoBadge`; **100% líneas/ramas/funciones** cubiertas con tests Node.
- `wwwroot/js/notificaciones.js`: carga pendientes al iniciar, autoabre el aviso más reciente sin abrir varios, polling cada 60 s, refresco en foco/visibilidad, render seguro con `.text()`/`.val()` (sin `innerHTML` con datos), confirmación con validación y CSRF (`site.js`), cierre de aviso obsoleto, botón Descartar (MarcarLeida), sin `fetch`.
- `Views/RegistroClima/Index.cshtml`: columna Origen con badges Automático/Manual y Confirmado, más atribución Open-Meteo.
- `wwwroot/js/views/registroClima.js`: soporte `?editar={id}` para abrir el modal de edición desde un aviso; leyenda al editar un automático; Bootstrap 5.

## 8. Configuración, operación y seguridad

- `appsettings.json`: sección no sensible `OpenMeteo` (`BaseUrl`, `Timezone`). No hay secretos nuevos para el MVP; `Automation:ApiKey` sigue viniendo de user-secrets/variable de entorno.
- n8n/Activepieces: programar `POST /api/automation/lluvia/consultar` diariamente (por ejemplo 07:00 ART) con header `x-api-key`; para reintentos/backfill usar `desde`/`hasta` (sin avisos por defecto) o `fecha` puntual.
- Logs estructurados con `ILogger`: conteos del job, warnings por campo/API y errores; no se loguean secretos.
- Multi-tenancy: query filters EF, write guard, system scope explícito y acotado en el job, RLS en `Notificaciones` y `RegistrosClima`; `Notificacion` es `ITenantEntity` estricta.
- Seguridad: API key fail-closed y comparación en tiempo constante; sin mass assignment de `Origen/Fuente/ClaveExterna/Confirmado/IdCampania/IdLicencia`; CSRF global + JS; XSS evitado en Razor/JS; autorización por rol en notificaciones; aislamiento por usuario/licencia en avisos (404 para ajenos).
- Límites conocidos: Open-Meteo es estimación grillada (no pluviómetro); no detecta granizo automáticamente; backfill máximo 92 días con forecast API; campos sin coordenadas no reciben lluvia automática; los avisos son por día (sin SignalR en tiempo real); tier free no comercial.

## 9. Pruebas y verificación

### Unitarias (`AgroForm.Tests`)

- `OpenMeteoServiceTests`: 76 tests — parseo, validaciones, respuestas incompletas, valores crudos, valores inválidos como `OPENMETEO_ERROR`, retry (408/429/5xx/excepciones), cancelación del caller propagada y timeout interno, configuración; 100% líneas/ramas de `OpenMeteoService`.
- `NotificacionServiceTests` + `NotificacionControllerTests`: 71 tests — agrupación, idempotencia, concurrencia de índice único vs otros errores (`DbUpdateException` no único → `DATABASE_ERROR`), roles/403, tipos, estados HTTP, confirmación/rollback, granizo, sync; 100% líneas/ramas de Service/Controller/VM.
- `LluviaAutomaticaServiceTests`: 46+ tests — creación/actualización/eliminación por corrección, confirmados, manuales, campañas/null, fechas ausentes, umbral/tope/redondeo, integración con `OpenMeteoService` real + handler falso, avisos agrupados, licencias, errores, cotas de fechas, guardado por registro, colisiones concurrentes de `ClaveExterna` y `DbUpdateConcurrencyException` (update/delete), cancelación del caller; 100% líneas/ramas de `LluviaAutomaticaService`.
- `RegistroClimaServiceTests` + `RegistroClimaControllerTests` + `AutomationControllerTests` + `ApiKeySecurityTests` + `ReportServiceTests`: validaciones nuevas (incluido `TipoClima` inválido), conversión automático→manual, absorción/eliminación de automáticos al cambiar campo/fecha y rechazo si hay manual en destino, granizo, campaña nullable, consultas sin campaña, endpoint con `RequestAborted`, mass assignment y regresiones de reportes históricos; 100% líneas/ramas de `RegistroClimaService`, `ConsultarLluvia` y `RegistroClimaVM`.
- Corrida final de cierre: **1271/1271 tests unitarios superados** (0 errores; la suite global incluye tests de otros agentes en paralelo y puede variar).
- Cobertura final de la funcionalidad (coverlet/cobertura, XML final): **100% líneas y 100% ramas** en `OpenMeteoService` (192/192 líneas, 90/90 ramas), `NotificacionService` (377/377, 80/80), `LluviaAutomaticaService` (320/320, 76/76), `RegistroClimaService` (236/236, 50/50), `NotificacionController` (114/114, 28/28), `AutomationController.ConsultarLluvia` (110/110, 26/26) y 100% de VMs/DTOs. En `ReportService.cs` las líneas y ramas modificadas para históricos/Open-Meteo quedaron al 100% (el resto del archivo preexistente queda fuera de alcance); los métodos preexistentes `ActualizarDolar`/`GenerarResumenSemanal` de `AutomationController` también quedan fuera de alcance.

### Integración SQL/RLS (`AgroForm.Tests.Integration`)

- `LluviaAutomaticaSqlTests`: 13 tests — esquema y columnas nuevas, FKs/compuestas, índices únicos filtrados, RLS de `Notificaciones` (filter + block insert/update/delete), `IdCampania` nullable, **migración desde esquema previo** con fila legacy y reejecución idempotente.
- `LluviaAutomaticaEfIntegrationTests`: 3 tests contra SQL Server real con `AppDbContext` y RLS — round-trip EF de `RegistroClima`/`Notificacion` (TINYINT `Origen`, BIT `Confirmado`), query filters, write guard/`TenantViolationException`, índice único `ClaveExterna` con `DbUpdateException` y manuales con `ClaveExterna` nula, y **concurrencia real** con dos contextos EF: `DbUpdateConcurrencyException` impide que el job pise o elimine un registro manual/confirmado.
- Verificación final con foco lluvia: **16/16 superadas** (`--filter "FullyQualifiedName~LluviaAutomatica"`). La suite global de integración comparte base/colección con tests de otros agentes en curso.

### JS / E2E (`AgroForm.Tests.E2E`)

- `npm run test:js`: **89/89** tests Node (6 suites; incluye 28 core + 28 `notificaciones.js` + 11 `modalClima.test.cjs` + tests de otros agentes), cobertura 100% de `notificaciones-core.js`.
- `npm run typecheck` (`tsc --noEmit`): OK; `npm run test:list`: 13 tests en 3 archivos.
- `npx playwright test tests/notificaciones-lluvia.spec.ts`: **4/4** tests autocontenidos (no requieren app ni credenciales), incluyendo render seguro y confirmación en Chromium. La suite E2E smoke autenticada completa no se ejecutó (requiere app en `https://localhost:7001` y credenciales `AGROFORM_E2E_*`).

### Comandos de verificación

```powershell
dotnet build AgroForm.sln --nologo
dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo
dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo --collect:"XPlat Code Coverage" --results-directory "<temp>\coverage"
dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo
cd AgroForm.Tests.E2E
npm run test:js
npm run typecheck
npm run test:list
npx playwright test tests/notificaciones-lluvia.spec.ts --reporter=list
```

### Revisión de código y auditoría externa

Un subagente revisor independiente controló los cambios en tres pasadas (revisión inicial, re-revisión de cierre y control final de residuales). Se corrigieron: fecha ausente de Open-Meteo tratada como 0, autorización por rol en `NotificacionController`/confirmación, filtros por tipo, estados HTTP, colisiones concurrentes (avisos y lote de `RegistrosClima` con guardado por registro), umbral/redondeo/tope, validaciones de `RegistroClimaService`, cotas de fechas, constructor fail-open del controller, retry Open-Meteo, y se ampliaron tests de migración/JS.

Una **auditoría externa independiente** posterior (agente general sin contexto previo) encontró 9 hallazgos adicionales (4 medios, 5 bajos) que fueron corregidos y confirmados como cerrados en una revisión de cierre:

1. **Duplicados al mover fecha/campo**: `UpdateAsync` ahora rechaza si el campo/fecha destino ya tiene un manual y elimina/absorbe los automáticos del destino (excluyendo el propio), sincronizando avisos; tests de ambos casos.
2. **Carrera job vs manual/confirmado**: `AppDbContext` marca `Origen` y `Confirmado` como concurrency tokens (con `Origen` como `byte`/`tinyint`, corrigiendo además el `InvalidCastException` real detectado por los tests EF SQL); `LluviaAutomaticaService` captura `DbUpdateConcurrencyException` en update/delete, limpia el tracker y no cuenta/pisa el registro. Validado con `LluviaAutomaticaEfIntegrationTests` contra SQL Server real.
3. **Reportes históricos**: `BuildAnalisisClimatico` y `BuildResumenEjecutivo` filtran lluvia por el rango de la campaña histórica (sin “Hoy” ni `DiasSinLluvia` negativos por lluvia posterior); tests de regresión y ramas modificadas al 100%.
4. **Modal Bootstrap 4/5**: `actividadRapida.js` migrado a `bootstrap.Modal.getOrCreateInstance` para `#modalClima` (y los demás modales del archivo), cierre + recarga al guardar y renombre del cargador para no pisar `cargarCamposParaClima` de `registroClima.js`; atribución Open-Meteo con link/CC BY 4.0 en `reporteCampos.js`; 11 tests nuevos `modalClima.test.cjs`.
5. **Operación/documentación**: runbook de despliegue (variables `OpenMeteo__*`, smoke y cron de lluvia), runbook de rotación de secretos (futura `OpenMeteo__ApiKey`), UAT I05 actualizado, estado del plan y changelog.
6. **Enum inválido**: `ValidateAsync` rechaza `TipoClima` fuera de `Lluvia/Granizo` en alta/edición.
7. **Valores inválidos de precipitación**: `OpenMeteoService` devuelve `OPENMETEO_ERROR` ante negativos/NaN/infinitos/overflow (ya no los convierte a 0, lo que podía borrar un automático); valores válidos `> 999,9` pasan crudos y el job los rechaza conservando el registro.
8. **Cancelación**: `OpenMeteoService` y el job propagan `OperationCanceledException` del caller; `AutomationController` conecta `HttpContext.RequestAborted` (con fallback `CancellationToken.None`).
9. **Código muerto**: eliminado el bloque `registroLluvia` sin uso en `RegistroClimaController.Create`.

### Veredicto de verificación final

- Build solución: **0 errores**.
- Unitarios: **1271/1271** superados en la corrida final; cobertura **100% líneas/ramas** en toda la funcionalidad de lluvia (y en las líneas modificadas de `ReportService`).
- Integración lluvia: **16/16** (13 SQL/RLS + 3 EF reales: mapeo TINYINT, query filters/RLS/write guard, índice único y concurrencia real).
- JS/E2E: **89/89** Node, `tsc --noEmit` OK, 13 tests listados, **4/4** Playwright de lluvia.
- Estado: **implementación cerrada y verificada**. Durante el cierre hubo fallos transitorios de tests/archivos de otros agentes en paralelo (SMTP/Registro/Mapster) que pasaron en reintentos o en la corrida final; no pertenecen a lluvia. No se ejecutó DDL sobre bases existentes ni despliegue. Un agente paralelo commiteó el árbol completo en `5f6bfdb`; esta tarea no ejecutó commit.

## 10. Archivos principales

- **Modelo/Datos:** `AgroForm.Model/RegistroClima.cs`, `AgroForm.Model/Notificacion.cs`, `AgroForm.Model/EnumClass.cs`, `AgroForm.Data/DBContext/AppDbContext.cs` (conversion `byte`/`tinyint` y concurrency tokens en `Origen`/`Confirmado`), `AgroForm.Model/Tenancy` (sin cambios en contratos).
- **Business:** `Contracts/OpenMeteoDto.cs`, `IOpenMeteoService.cs`, `LluviaAutomaticaDto.cs`, `ILluviaAutomaticaService.cs`, `NotificacionDto.cs`, `INotificacionService.cs`; `Services/OpenMeteoService.cs`, `LluviaAutomaticaService.cs`, `NotificacionService.cs`, `RegistroClimaService.cs`, `ReportService.cs` (refactor de pronóstico y filtros históricos).
- **Web/UI:** `Controllers/AutomationController.cs`, `NotificacionController.cs`, `RegistroClimaController.cs`; `Models/RegistroClimaVM.cs`, `NotificacionVM.cs`; `Views/Shared/_Layout.cshtml`, `Views/RegistroClima/Index.cshtml`; `wwwroot/js/notificaciones-core.js`, `notificaciones.js`, `wwwroot/js/views/registroClima.js`, `wwwroot/js/views/actividadRapida.js` (Bootstrap 5 y handlers de clima), `wwwroot/js/views/reporteCampos.js` (atribución); `appsettings.json`.
- **SQL:** `Script SQL/base_datos.sql`, `migracion_2026_12.sql`, `IX_indices.sql`, `rls_multitenancy.sql`.
- **Tests:** `AgroForm.Tests/Services/OpenMeteoServiceTests.cs`, `NotificacionServiceTests.cs`, `NotificacionControllerTests.cs`, `LluviaAutomaticaServiceTests.cs`, `RegistroClimaServiceTests.cs`, `RegistroClimaControllerTests.cs`, `AutomationControllerTests.cs`, `ReportServiceTests.cs`, `ServiceTestBase.cs`; `AgroForm.Tests/Security/ControllerMassAssignmentTests.cs`, `ApiKeySecurityTests.cs`; `AgroForm.Tests.Integration/LluviaAutomaticaSqlTests.cs`, `LluviaAutomaticaEfIntegrationTests.cs`; `AgroForm.Tests.E2E/js-tests/` (`notificaciones-core`, `notificaciones-js`, `modalClima`), `tests/notificaciones-lluvia.spec.ts`.
- **Docs/operación:** `plans/plan-lluvia-automatica-2026-12.md`, este documento, `docs/produccion/runbook-despliegue.md`, `docs/produccion/runbook-rotacion-secretos.md`, `docs/produccion/uat-go-live.md`, `version.md`.

## 11. Fuera de alcance / próximos pasos

- Lluvia por lote, estaciones meteorológicas/pluviómetros IoT, pronóstico persistido, alertas push/email/SMS, notificaciones en tiempo real (SignalR), backfill histórico > 92 días y fuentes alternativas (SMN/ERA5/NASA POWER) quedan para iteraciones futuras.
- Migrar Open-Meteo a plan comercial con API key y evaluar agrupación/preferencias de avisos si crece el volumen de licencias.
