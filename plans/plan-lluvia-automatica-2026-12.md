# Plan: registro automático de lluvia por campo

> **Fecha:** diciembre 2026
> **Estado:** implementado y verificado (MVP)
> **Alcance:** `AgroForm.Model`, `AgroForm.Data`, `AgroForm.Business`, `AgroForm.Web`, `Script SQL/`, tests y documentación operativa.

## 1. Objetivo y decisiones cerradas

Registrar automáticamente, todos los días, cuánto llovió en cada `Campo` que tenga coordenadas, usando **Open-Meteo gratis** como fuente de datos para el MVP.

Decisiones acordadas con el usuario:

| Tema | Decisión |
|---|---|
| Fuente | Open-Meteo free (`api.open-meteo.com`), sin API key por ahora. |
| Granularidad | Por **campo y día local** (`America/Argentina/Buenos_Aires`). No por lote. |
| Datos a guardar | Solo lluvia (`TipoClima.Lluvia`). No se infiere granizo automáticamente; el granizo lo confirma el usuario. |
| Precedencia | **El registro manual pisa al automático** del mismo campo y fecha. |
| Campaña | Se registra la lluvia **aunque no exista campaña** que cubra esa fecha. Si hay una campaña que contiene la fecha, se vincula; si no, queda con `IdCampania = null`. |
| Aviso al usuario | **Un solo aviso agrupado por licencia, día y administrador**, aunque llueva en varios campos. Abre un **mini modal** con la lista (campo, fecha, mm) para aceptar los datos, modificarlos y marcar si hubo granizo o no. |
| Disparador | Endpoint existente `POST /api/automation/lluvia/consultar` (API key `Automation:ApiKey`) invocado por n8n; mismo patrón que satélite. |
| Datos existentes | Los reportes, gráficos y alertas que ya consumen `RegistroClima` siguen funcionando y pasan a incluir la lluvia automática. |

> **Nota de licencia Open-Meteo:** el tier gratuito es para uso no comercial y los datos son CC BY 4.0 (requiere atribución visible). Para este MVP se acepta; antes de comercializar AgroForm hay que migrar a un plan pago con API key o reevaluar el proveedor. Dejar el cambio de endpoint/key encapsulado en el cliente HTTP para que sea una configuración, no una reescritura.

---

## 2. Estado actual relevante

| Pieza | Estado | Implicancia para el plan |
|---|---|---|
| `AgroForm.Model/RegistroClima.cs` | `EntityBaseWithLicencia`, `IEntityBaseWithCampania`; `IdCampania` `int` obligatorio; `Fecha`, `Milimetros`, `TipoClima`, `Observaciones`, `IdCampo` | Hay que agregar origen/fuente/clave externa/confirmación y permitir `IdCampania` nullable. |
| `Script SQL/base_datos.sql` (`RegistrosClima`) | `IdCampania INT NOT NULL`; sin `Origen`; índice solo por `IdLicencia` | Cambios de esquema manuales; sin migraciones EF. |
| `AgroForm.Model/Campo.cs` | Tiene `Latitud`, `Longitud`, `CoordenadasPoligono` | `campo.js` guarda el centro del polígono; campos sin coordenadas quedan fuera del job. |
| `AgroForm.Business/Services/RegistroClimaService.cs` | CRUD genérico + `GetByCampaniaAsync`, `GetRegistroClimasAsync`, `GetRegistroClimasHistoricoAsync`; hoy filtra por `IdCampania == campaña activa` | Ajustar para incluir registros sin campaña y aplicar regla manual vs automático. |
| `AgroForm.Web/Controllers/RegistroClimaController.cs` | CRUD administrativo y `GetDatosLluvia` | Mantener autorización `Administrador`; la creación/edición manual debe pasar por las nuevas reglas del service. |
| `AgroForm.Web/Views/RegistroClima/Index.cshtml` + `wwwroot/js/views/registroClima.js` | Tabla server-rendered y modal compartido de clima | Agregar columna/badge de origen y atribución; opcional autoapertura `?editar=id`. |
| `AgroForm.Business/Services/ReportService.cs` | Ya consulta Open-Meteo para condiciones/pronóstico (`ObtenerDatosOpenMeteoAsync`) y consume `campo.RegistrosClima` por fecha | Extraer/centralizar cliente Open-Meteo; verificar que la lluvia automática sin campaña entre en los cálculos por fecha; ya cuenta registros `TipoClima.Granizo`. |
| `AgroForm.Web/Controllers/AutomationController.cs` | Stub `POST api/automation/lluvia/consultar` protegido con `x-api-key`; no llama a ningún service | Completar el endpoint y conectar con el nuevo service. |
| Notificaciones | **No existe** entidad, servicio ni UI de notificaciones (solo Toastr/SweetAlert y `AddSignalR()` sin hubs) | Se crea una tabla `Notificaciones` mínima, multi-tenant, y una campana/modal en el layout. |
| Multi-tenancy | `RegistroClima` es `ITenantEntity` con query filter, write guard, RLS y tests de arquitectura (`TenancyArchitectureTests`, `RlsTests`) | Toda tabla nueva (`Notificaciones`) debe declarar `ITenantEntity`, ir en `rls_multitenancy.sql` y en los scripts SQL. |

---

## 3. Modelo de datos y cambios SQL

### 3.1 Cambios en `RegistrosClima` / `RegistroClima`

| Campo | Tipo | Cambio | Uso |
|---|---|---|---|
| `IdCampania` | `INT NULL` | Pasar de `NOT NULL` a nullable | Permite lluvia fuera de campaña. Deja de implementarse `IEntityBaseWithCampania` en `RegistroClima`. |
| `Origen` | `TINYINT NOT NULL DEFAULT 0` | Nuevo | Enum `OrigenRegistroClima`: `Manual = 0`, `Automatico = 1`. Default `0` para filas existentes. |
| `Fuente` | `NVARCHAR(50) NULL` | Nuevo | `"Open-Meteo"` en registros automáticos; `NULL` en manuales. |
| `ClaveExterna` | `NVARCHAR(100) NULL` | Nuevo | Idempotencia: `"openmeteo:{IdCampo}:{yyyy-MM-dd}"`; `NULL` en manuales. |
| `Confirmado` | `BIT NOT NULL DEFAULT 0` | Nuevo | Indica que el usuario aceptó los datos desde el modal (aunque el registro siga siendo `Automatico`). El job no modifica/elimina automáticos confirmados. |

Índices:

- `UX_RegistrosClima_ClaveExterna`: único filtrado `WHERE ClaveExterna IS NOT NULL` (impide duplicados del job ante reintentos/concurrencia).
- `IX_RegistrosClima_IdCampo_Fecha`: lookup por campo/fecha para detectar manuales, resolver upsert y consultar.
- Mantener `IX_RegistrosClima_IdLicencia`.

Consecuencias en código:

- `RegistroClima` deja de implementar `IEntityBaseWithCampania`; `IdCampania`/`Campania` pasan a nullable.
- `ServiceBase.CreateAsync` ya no asigna `IdCampania` automáticamente para esta entidad: `RegistroClimaService` debe setearlo explícitamente en la creación manual (la campaña activa del `IUserContext`, o `null` si no hay).
- `Campania.RegistrosClima` sigue existiendo con FK opcional (`DeleteBehavior.Restrict`); en SQL la FK actual admite `NULL` en `IdCampania`.
- Revisar todos los usos de `RegistroClima.IdCampania` (servicio, reportes, tests) para no asumir no-null.
- `Confirmado` aplica principalmente a registros automáticos: nace `0`; al aceptar/modificar desde el aviso pasa a `1`. Los manuales pueden crearse con `1` o quedar en `0` sin efecto (el job nunca toca manuales).

### 3.2 Nueva tabla `Notificaciones` / entidad `Notificacion`

`Notificacion : EntityBaseWithLicencia` (`ITenantEntity` estricta). Un registro representa un **aviso agrupado** para un administrador, una licencia y un día de lluvia; agrupa todos los campos llovidos de ese día.

| Campo | Tipo | Notas |
|---|---|---|
| `Id` | `INT IDENTITY PK` | |
| `IdLicencia` | `INT NOT NULL` | De la licencia dueña de los campos/registros; FK a `Licencias` (`ON DELETE CASCADE`). |
| `IdUsuario` | `INT NOT NULL` | Destinatario: administrador activo de la licencia. FK a `Usuarios` (`NO ACTION`). |
| `Tipo` | `INT NOT NULL` | Enum `TipoNotificacion`: `LluviaAutomatica = 1`. |
| `FechaReferencia` | `DATETIME NOT NULL` | Día de la lluvia (medianoche local). Clave del grupo. |
| `Mensaje` | `NVARCHAR(500) NULL` | Resumen para la campana, p. ej. `"Se registraron lluvias automáticas en 3 campos el 20/12/2026."` (se regenera/actualiza si cambia la cantidad de campos). |
| `Leida` | `BIT NOT NULL DEFAULT 0` | Estado por usuario. |
| `FechaLeida` | `DATETIME NULL` | |
| Auditoría | `RegistrationDate/User`, `ModificationDate/User` | Heredados de `EntityBase`. |

No habrá una fila por campo: los campos/valores se consultan desde `RegistrosClima` para la licencia y `FechaReferencia` al abrir el modal. Si el job reintenta y corrige mm antes de que el usuario confirme, el modal muestra el valor actualizado.

Índices:

- `IX_Notificaciones_IdLicencia`.
- `IX_Notificaciones_IdUsuario_Leida`: consulta de campana por usuario.
- `UX_Notificaciones_IdLicencia_IdUsuario_Tipo_FechaReferencia`: único para no duplicar avisos del mismo día/usuario ante reintentos.

Relaciones/borrado:

- `IdLicencia` → `Licencias(Id)` `ON DELETE CASCADE`, consistente con tablas de tenant.
- `IdUsuario` → `Usuarios(Id)` `NO ACTION`.
- Sin `IdRegistroClima`/`IdCampo`/`IdCampania`/`IdLote`: no requiere entradas nuevas en `fks_compuestas.sql`.

### 3.3 Scripts SQL y EF Core

No hay migraciones EF (`agroform-sql-script`):

1. `Script SQL/base_datos.sql`:
   - `RegistrosClima`: `IdCampania INT NULL`, columnas `Origen`, `Fuente`, `ClaveExterna`, `Confirmado`.
   - Crear tabla `Notificaciones` con FKs e índices.
2. `Script SQL/migracion_2026_12.sql` (o nuevo script incremental revisado si el release lo amerita, referenciado también por `SqlServerFixture`):
   - Batches idempotentes (`IF COL_LENGTH(...) IS NULL`) para las columnas nuevas; default 0 en `Origen`/`Confirmado` para filas existentes.
   - `ALTER TABLE dbo.RegistrosClima ALTER COLUMN IdCampania INT NULL` (idempotente verificando `is_nullable`).
   - Crear `Notificaciones` si no existe.
3. `Script SQL/IX_indices.sql`:
   - `UX_RegistrosClima_ClaveExterna`, `IX_RegistrosClima_IdCampo_Fecha`, `IX_Notificaciones_IdLicencia`, `IX_Notificaciones_IdUsuario_Leida`, `UX_Notificaciones_IdLicencia_IdUsuario_Tipo_FechaReferencia` (con `IF NOT EXISTS`).
4. `Script SQL/rls_multitenancy.sql`:
   - Agregar `Notificaciones` a `dbo.TenantPolicy` con `fn_TenantStrictPredicate(IdLicencia)` para `SELECT` y los tres `BLOCK` (`AFTER INSERT`, `AFTER UPDATE`, `BEFORE DELETE`) con `fn_TenantWritePredicate`.
5. `Script SQL/fks_compuestas.sql`: sin cambios obligatorios; **verificar** que la FK compuesta existente `(IdCampania, IdLicencia)` sigue siendo válida con `IdCampania` nullable (en SQL Server MATCH SIMPLE permite NULL y no valida la relación).
6. `AgroForm.Data/DBContext/AppDbContext.cs`:
   - `DbSet<Notificacion> Notificaciones`.
   - Configuración de `Notificacion` (tabla, longitudes, índices filtrados, relaciones y `DeleteBehavior`).
   - Configuración de `RegistroClima`: `IdCampania` opcional, max lengths de `Fuente`/`ClaveExterna`, `Confirmado` default, índices `ClaveExterna` único filtrado e `IdCampo/Fecha`.
   - No usar `IgnoreQueryFilters()`.

> **Regla operativa:** no ejecutar DDL sobre una base existente sin autorización explícita y backup. La suite de integración valida los scripts sobre una base descartable.

---

## 4. Integración con Open-Meteo (MVP gratis)

### 4.1 Cliente compartido

- Nueva interfaz `IOpenMeteoService` y service `OpenMeteoService` en `AgroForm.Business` (registro automático por convención; sin tocar `Program.cs` para DI del service).
- Extraer los DTOs `OpenMeteoResponse`/`OpenMeteoCurrent`/`OpenMeteoDaily` hoy embebidos en `ReportService` a `AgroForm.Business/Contracts/OpenMeteoDto.cs`, y reutilizar el cliente en `ReportService` y en el job de lluvia (evitar HTTP duplicado).
- Configuración no sensible en `appsettings.json`:
  ```json
  "OpenMeteo": {
    "BaseUrl": "https://api.open-meteo.com",
    "Timezone": "America/Argentina/Buenos_Aires"
  }
  ```
  Sin API key en el MVP. Dejar preparado el punto de extensión para `OpenMeteo__ApiKey`/endpoint `customer-api.open-meteo.com` cuando se pase a plan pago (no commitear secretos; actualizar runbook de rotación si se agrega).
- Named HttpClient `"OpenMeteo"` con timeout corto (p. ej. 15 s) y Polly retry acotado para errores transitorios/429 respetando rate limit; no loguear query strings con potenciales secretos a futuro.
- Formatear lat/lon con `CultureInfo.InvariantCulture` (el repo usa cultura es-AR y coma decimal).
- Atribución visible: `"Datos meteorológicos: Open-Meteo (CC BY 4.0)"` con link en la página de Clima, en el modal de aviso y en el reporte donde se muestre la fuente.

### 4.2 Método y parámetros

`IOpenMeteoService.ObtenerPrecipitacionDiariaAsync(double latitud, double longitud, DateTime desde, DateTime hasta, CancellationToken ct = default)`

- Endpoint `GET {BaseUrl}/v1/forecast` con:
  - `latitude`, `longitude`
  - `daily=precipitation_sum`
  - `timezone=America/Argentina/Buenos_Aires`
  - `past_days` calculado para cubrir `[desde, hasta]` (máximo 92 días hacia atrás en el tier gratuito; default job: ayer) y `forecast_days=1` (se descarta hoy/futuro).
- Parsear `daily.time` (`yyyy-MM-dd`, `InvariantCulture`) y `daily.precipitation_sum` alineados por índice; devolver lista de `PrecipitacionDiariaDto { DateTime Fecha; decimal Milimetros; }`.
- Solo días cerrados (fecha < hoy en hora Argentina). Timezone de negocio con `TimeHelper.GetArgentinaTime()`.
- Validar coordenadas (`lat` -90..90, `lon` -180..180); si el campo no tiene ambas, omitirlo sin llamar a la API.
- Errores por campo: loguear warning con `IdCampo`/`IdLicencia` y seguir con el siguiente; nunca abortar todo el lote por un fallo de red. `OperationResult` o resultado con error controlado para el job.

---

## 5. Job de lluvia automática y endpoint de automatización

### 5.1 Service de aplicación

Nuevo `ILluviaAutomaticaService` / `LluviaAutomaticaService` en `AgroForm.Business` (mismo patrón que `SateliteService` para integraciones; usa `IUnitOfWork`, `IOpenMeteoService`, `ITenantScopeAccessor`, `ILogger`).

Métodos propuestos:

- `ProcesarDiaAsync(DateTime fecha, int? idLicencia = null, bool notificar = true)`.
- `ProcesarRangoAsync(DateTime desde, DateTime hasta, int? idLicencia = null, bool notificar = false)` (backfill acotado; por defecto sin notificar para no inundar).

DTOs en `AgroForm.Business/Contracts/LluviaAutomaticaDto.cs`:

- Request/parámetros: fecha individual o rango, `idLicencia` opcional, `notificar`.
- `ResumenLluviaAutomaticaDto`: `FechaDesde`, `FechaHasta`, `CamposProcesados`, `RegistrosCreados`, `RegistrosActualizados`, `RegistrosEliminadosPorCorreccion`, `OmitidosSinCoordenadas`, `OmitidosPorManual`, `OmitidosConfirmados`, `SinLluvia`, `NotificacionesCreadas`, `Errores` (conteos; detalle solo en logs).

Flujo:

1. Abrir `using var _ = _tenantAccessor.BeginSystemScope("job lluvia automática")` **dentro del método del service**, acotado a la operación batch (no en middleware ni en el controller).
2. Consultar campos con `Latitud != null && Longitud != null` (y opcionalmente `idLicencia == X`). Para cada campo usar `campo.IdLicencia!.Value` explícito al crear filas (el write guard no valida en system scope).
3. Consultar Open-Meteo por campo/rango; filtrar fechas cerradas y valores `>= 0.1 mm` (redondear a 1 decimal; validar rango razonable 0..999.9).
4. Para cada fecha:
   - **Manual existe**: buscar `RegistroClima` de la licencia/campo/fecha con `TipoClima == Lluvia` y `Origen == Manual` (comparar rango `[Fecha.Date, Fecha.Date.AddDays(1))`). Si existe → omitir, no crear ni notificar.
   - Buscar registro automático por `ClaveExterna = $"openmeteo:{campo.Id}:{fecha:yyyy-MM-dd}"` o `(IdCampo, Fecha, Origen=Automatico)`.
   - Si existe automático y `Confirmado == true` → omitir (no pisa un dato ya aceptado por el usuario); contar `OmitidosConfirmados`.
   - Si no existe y `mm >= 0.1`: crear `RegistroClima` con:
     - `IdLicencia = campo.IdLicencia.Value`, `IdCampo = campo.Id`, `IdCampania` = campaña de la licencia que contiene la fecha o `null` si no hay;
     - `Fecha = fecha.Date`, `Milimetros = redondeado`, `TipoClima = Lluvia`, `Origen = Automatico`, `Fuente = "Open-Meteo"`, `ClaveExterna = ...`, `Confirmado = false`, `Observaciones = null`;
     - `RegistrationUser`/auditoría los completa el write guard/system scope (opcionalmente usuario `"job-lluvia-automatica"`).
   - Si existe automático no confirmado y cambió el valor: actualizar `Milimetros` (y auditoría); no duplicar notificación. Si la API ahora informa `< 0.1`/0, eliminar el registro automático no confirmado (corrección) y actualizar/eliminar el aviso del día si corresponde.
   - Si existe automático no confirmado y el valor no cambió: contar sin cambios.
5. Después de procesar todos los campos de una licencia para una fecha, si `notificar == true` y hubo al menos un registro automático de lluvia para esa licencia/fecha, crear **un único aviso agrupado por administrador** (ver sección 6). No crear uno por campo.
6. Determinar la campaña por fecha **sin exigir que exista**: query `Campanias` con `IdLicencia == campo.IdLicencia`, `FechaInicio <= fecha` y `(FechaFin == null || FechaFin >= fecha)`; si hay varias, la de `FechaInicio` más reciente (o la que esté `EnCurso`); si no hay, `IdCampania = null`. Nunca omitir la lluvia por falta de campaña.
7. Guardar en lotes por transacciones razonables; capturar errores por campo para continuar; devolver `OperationResult<ResumenLluviaAutomaticaDto>`.
8. Idempotencia: el índice único de `ClaveExterna` + la búsqueda previa hacen que reintentar el mismo día sea seguro; ante colisión por concurrencia, tratar como "ya existe" y no duplicar.

### 5.2 Endpoint `AutomationController`

Completar el stub existente `POST /api/automation/lluvia/consultar`:

- Validación de `x-api-key` contra `Automation:ApiKey` (mismo patrón actual; si la configuración está vacía, rechazar). `[IgnoreAntiforgeryToken]`.
- Parámetros por query string (permite invocar sin body desde n8n, igual que `SateliteController/GetLotesPendientes`):
  - sin parámetros → procesa **ayer** en hora Argentina, todas las licencias, `notificar = true`;
  - `fecha=yyyy-MM-dd` → un día puntual (no futuro);
  - `desde`/`hasta` → rango acotado (máx. 92 días; rechazar futuro/rango invertido); por defecto `notificar=false` en modo rango, salvo `notificar=true` explícito;
  - `idLicencia` opcional para filtrar;
  - `notificar` opcional (default según el modo).
- Respuesta JSON `{ success, message, data: ResumenLluviaAutomaticaDto }` con 200 en éxito (aunque haya errores parciales, incluidos en el resumen) y 400 por parámetros inválidos / 401 por API key inválida; no exponer excepciones internas.
- Logs: inicio/fin con conteos, `IdLicencia`/`IdCampo`/fecha para warnings y errores; no loguear secretos ni payloads completos de otras licencias.
- n8n: programar cron diario (p. ej. 07:00 ART) con `POST /api/automation/lluvia/consultar` + header `x-api-key`; reintento opcional. Documentar en `docs/produccion/runbook-despliegue.md` y aclarar que `Automation:ApiKey` ya existe.

---

## 6. Aviso agrupado y mini modal de lluvia

### 6.1 Generación del aviso (backend)

Al finalizar el procesamiento de una licencia/fecha con al menos un registro automático de lluvia y `notificar == true`:

1. Dentro del system scope, obtener los usuarios activos con `Rol == Roles.Administrador` e `IdLicencia == campo.IdLicencia` (solo ellos pueden editar `RegistroClima` por `ValidarAutorizacion`; no notificar `Operador` ni `SuperAdmin` global).
2. Por cada administrador, crear/actualizar **una** `Notificacion` con `Tipo = LluviaAutomatica`, `FechaReferencia = fecha.Date`, `Mensaje` resumen (p. ej. `"Se registraron lluvias automáticas en 3 campos el 20/12/2026."`), `Leida = false`. Si ya existe para `(IdLicencia, IdUsuario, Tipo, FechaReferencia)`, reutilizarla y actualizar el mensaje si cambió la cantidad de campos; no crear duplicados.
3. Si no hay administradores activos, no crear avisos pero la lluvia queda guardada.
4. Backfill/rango: `notificar=false` por defecto → no crear avisos. Reintento diario del mismo día: reutiliza el aviso existente.

### 6.2 API de avisos

Nuevo `NotificacionController` con `[Authorize(AuthenticationSchemes = "AgroFormAuth")]`, `[Route("[controller]/[action]")]` (acciones dedicadas, sin CRUD genérico):

- `GET /Notificacion/GetPendientes`: avisos no leídos del usuario autenticado (`IdUsuario == _userContext.IdUsuario`, filtrado además por tenant vía query filter), ordenados por `FechaReferencia` descendente, límite razonable (p. ej. 20). Devuelve `{ success, data: [{ id, fechaReferencia, mensaje, cantidadCampos }] }`; si un aviso ya no tiene registros automáticos pendientes, marcarlo leído/ignorarlo.
- `GET /Notificacion/GetAvisoLluvia/{id}`: valida que el aviso pertenezca al usuario actual (query filter + `IdUsuario`; si no → `NotFound`). Devuelve:
  - cabecera: `id`, `fechaReferencia`, `mensaje`;
  - `items`: registros `RegistroClima` de la licencia, `FechaReferencia` (rango del día), `TipoClima == Lluvia`, `Origen == Automatico` (pendientes/confirmados del día), con `idRegistroClima`, `idCampo`, `campoNombre`, `fecha`, `milimetros`, `confirmado`, `huboGranizo` (true si ya existe algún `RegistroClima` `TipoClima == Granizo` para ese campo/fecha).
  - Si no hay ítems, marcar el aviso leído y devolver lista vacía (o `NotFound` controlado).
- `POST /Notificacion/ConfirmarLluvia`: body `{ idNotificacion, items: [{ idRegistroClima, milimetros, huboGranizo }] }`. `[ValidateAntiForgeryToken]` (global) y `X-CSRF-TOKEN` vía `site.js`.
  - Validar aviso propio y que cada `idRegistroClima` corresponda a la licencia/fecha del aviso, sea `TipoClima == Lluvia`, `Origen == Automatico` (o ya confirmado del mismo aviso); si no → `NotFound`/`BadRequest` sin modificar nada (transacción).
  - Para cada ítem:
    - Validar `milimetros > 0` (rango razonable 0.1..999.9) y redondear 1 decimal.
    - Si `milimetros` **cambió** respecto del registro: actualizar `Milimetros`, convertir a `Origen = Manual`, `Fuente = null`, `ClaveExterna = null`, `Confirmado = true`, actualizar auditoría.
    - Si `milimetros` **no cambió**: aceptar el dato automático → `Confirmado = true`, mantiene `Origen = Automatico`, `Fuente = "Open-Meteo"` y `ClaveExterna` (el job ya no lo modifica ni elimina).
    - **Granizo**: si `huboGranizo == true` y no existe registro `Granizo` para ese campo/fecha → crear `RegistroClima` con `TipoClima = Granizo`, `Milimetros = 0`, `Fecha = fecha`, `IdCampo`, `IdLicencia`, `IdCampania = IdCampania del registro de lluvia` (o campaña de la fecha/null), `Origen = Manual`, `Fuente = null`, `ClaveExterna = null`, `Confirmado = true`, `Observaciones = "Granizo confirmado desde aviso de lluvia automática"`. Si `huboGranizo == false` y existían registros `Granizo` para ese campo/fecha → eliminarlos (el usuario está corrigiendo explícitamente el estado; si eran manuales previos, la UI ya los mostraba marcados).
  - Marcar el aviso como leído (`Leida = true`, `FechaLeida = TimeHelper.GetArgentinaTime()`) y, opcionalmente, marcar leídas las demás notificaciones del mismo grupo/licencia/fecha para que no quede pendiente a otro administrador. Si hay error, rollback completo.
  - Devolver `GenericResponse` con mensaje de éxito.
- `POST /Notificacion/MarcarLeida/{id}`: opcional para cerrar el aviso sin confirmar ("Recordar más tarde" no marca; "Descartar" solo marca leído). Mantener validación de pertenencia y antiforgery.

### 6.3 UI: campana + mini modal

- `Views/Shared/_Layout.cshtml`:
  - Botón de campana (`ph-bell`) con badge de avisos pendientes en la barra superior. Al hacer clic abre un desplegable con los avisos pendientes (fecha + resumen + botón `Revisar`); si hay uno solo, abre directo el modal.
  - Modal Bootstrap 5 `#modalAvisoLluvia` (en layout o parcial compartida) con:
    - título "Lluvia registrada automáticamente — {fecha}";
    - tabla con columnas **Campo | Fecha | Lluvia (mm) | ¿Hubo granizo?**;
    - `Lluvia (mm)`: input `type="number"` editable, step 0.1, min 0.1, prefill con el valor automático;
    - `¿Hubo granizo?`: checkbox/switch por fila, prefill según `huboGranizo`;
    - nota de fuente/atribución: `"Datos estimados por Open-Meteo (CC BY 4.0). Podés aceptarlos o corregirlos."`;
    - footer: `Confirmar` (acepta los valores sin cambios o guarda los modificados; un solo endpoint) y `Cerrar` / `Recordar más tarde` (no modifica datos ni marca leído).
  - Incluir `~/js/notificaciones.js` después de `site.js`.
- `wwwroot/js/notificaciones.js`:
  - Al cargar: `GET /Notificacion/GetPendientes`; actualizar badge; si hay al menos un aviso pendiente, abrir automáticamente el mini modal del más reciente (los demás quedan en la campana; nunca abrir varios modales a la vez).
  - Polling cada 60 s y al volver a foco de pestaña; si aparece un aviso nuevo, actualizar badge y mostrarlo (si no hay modal abierto, abrir el nuevo).
  - Al abrir/revisar: `GET /Notificacion/GetAvisoLluvia/{id}`; renderizar filas con `.text()`/`escapeHtml` (nunca `innerHTML` con datos); si no hay ítems, cerrar y refrescar.
  - `Confirmar`: validar inputs en cliente; `POST /Notificacion/ConfirmarLluvia` con `$.ajax` (token CSRF automático de `site.js`); al éxito mostrar `mostrarExito`, cerrar modal, actualizar campana; si falla mostrar `mostrarError` y mantener modal abierto.
  - Si en el modal se modifica el mm o el granizo, el backend convierte el registro a manual y/o crea/borra el registro de granizo; no hay que llamar a endpoints de `RegistroClima` desde el modal.
- `RegistroClima` Index/JS:
  - `Views/RegistroClima/Index.cshtml`: columna/badge `Origen` (`Manual` / `Automático`), mostrar `Confirmado` si aplica y atribución Open-Meteo. Los registros `Granizo` creados desde el modal aparecen como cualquier registro de clima (tipo Granizo, sin mm).
  - `registroClima.js`: mantener edición/eliminación existentes; si se navega con `?editar=id` (opcional desde notificación/links) abrir el modal de edición existente. Al editar un registro automático mostrar leyenda "Registro automático (Open-Meteo). Al guardar pasará a manual." (la lógica real está en el service).
  - `RegistroClimaController.Index`: incluir registros sin campaña (ver sección 8).

---

## 7. Regla manual pisa automático y confirmación (detalle)

Implementar en `RegistroClimaService` (no en controller):

1. **Crear manual** (`CreateAsync`):
   - Validar campo de la licencia (existente).
   - Forzar en servidor `Origen = Manual`, `Fuente = null`, `ClaveExterna = null`, `Confirmado = true` (ignorar cualquier valor del DTO; agregar propiedades a `[NonUpdatable]` y test de mass assignment).
   - `IdCampania = _userContext.IdCampaña` (comportamiento manual actual; puede quedar null si no hay campaña activa).
   - Si existe un registro automático de lluvia para el mismo campo y fecha (`TipoClima == Lluvia`, rango del día): **convertir ese registro** a manual con los datos ingresados (mismo `Id`; actualizar auditoría; limpiar `Fuente`/`ClaveExterna`; `Confirmado = true`) en lugar de insertar una fila duplicada que sume doble en reportes. Si el manual es de otro tipo (granizo) no convertir la lluvia automática; se registra normalmente.
2. **Editar** (`UpdateAsync`):
   - Cargar original filtrado por licencia; validar campo.
   - Si `original.Origen == Automatico`: convertir a `Manual`, `Fuente = null`, `ClaveExterna = null`, `Confirmado = true`; preservar `IdCampania` original (no mover campaña en update); actualizar solo campos mutables (fecha/mm/tipo/observaciones/campo según reglas existentes).
   - Si ya es manual: editar normalmente (mantener `Confirmado = true`).
   - Aplicar validaciones de mm/tipo (lluvia > 0; coherencia granizo sin mm si aplica) y mantener `[NonUpdatable]` en `Origen`, `Fuente`, `ClaveExterna`, `IdCampania`, `Confirmado`.
3. **Eliminar**:
   - Si se borra un registro, limpiar/eliminar avisos pendientes si quedan sin ítems (o recalcular su resumen); un borrado de admin de una fila automática no debe dejar un aviso que abra vacío. Si hay registro de granizo creado desde el modal y se elimina la lluvia, el granizo queda como registro independiente (el usuario puede borrarlo desde Clima).
4. **Job**:
   - Si existe manual del día → no crea ni modifica automático (respeta la decisión humana).
   - Si existe automático `Confirmado == true` → no lo modifica ni elimina (respeta el dato aceptado).
   - Si existe automático no confirmado y no hay manual → actualiza mm si la API corrige; nunca pisa un manual.
   - Si usuario confirma/modifica desde el modal y el job se reintenta → encuentra manual o auto confirmado y no toca.
5. **Aviso agrupado**: confirmar o modificar desde el modal marca `Confirmado = true` en los registros de lluvia y `Leida = true` en la notificación; el aviso deja de aparecer. Si el usuario cierra sin confirmar, queda pendiente y el modal/campana lo vuelve a mostrar.

---

## 8. Ajustes de consultas, reportes y UI existentes

- `RegistroClimaService`:
  - `GetByCampaniaAsync(int? idCampania)`: incluir `IdCampania == idCampania || IdCampania == null` para que la página de Clima muestre también la lluvia fuera de campaña (actualizar tests existentes).
  - `GetRegistroClimasAsync(meses, idCampo)`: quitar filtro por `IdCampania` de la campaña activa; filtrar por fecha (últimos N meses), `Lluvia/Granizo` e `IdCampo` opcional. Así el gráfico de lluvia incluye registros sin campaña.
  - `GetRegistroClimasHistoricoAsync(meses, idCampo)`: mismo criterio, quitar filtro por campaña; comparar período del año anterior por fecha.
  - `GetAllByCamapniaAsync` genérico ya no aplica a `RegistroClima` al dejar de implementar `IEntityBaseWithCampania`; verificar que ningún otro código dependa de eso.
- `ReportService`:
  - `campo.RegistrosClima` se carga completo; los cálculos de lluvia ya filtran por fechas (`BuildAnalisisClimatico`, `BuildResumenEjecutivo`). Verificar que la lluvia con `IdCampania == null` entre en “Última lluvia”, acumulados y alertas; los registros `Granizo` (incluidos los creados desde el modal) ya se cuentan como granizo/heladas existentes; agregar tests.
  - Mostrar atribución Open-Meteo en el bloque climático/reporte donde se muestre la fuente automática.
- `RegistroClimaController` / `RegistroClimaVM`:
  - Exponer `Origen`, `OrigenString`/`EsAutomatico`, `Fuente`, `Confirmado` en la lectura de la vista; no confiar en esos campos desde el payload.
  - Mantener `ValidarAutorizacion(new[] { Roles.Administrador })` en Create/Update/Delete; `GetDatosLluvia` sigue autenticado.
- Vista de `Campo` (opcional MVP pero recomendado): indicador/advertencia en campos sin `Latitud`/`Longitud` poligonal ("Sin ubicación: no recibe lluvia automática") para que el usuario sepa por qué no le llega el registro.

---

## 9. Archivos afectados (mapa de implementación)

| Capa | Archivos |
|---|---|
| Modelo | `AgroForm.Model/RegistroClima.cs`, `AgroForm.Model/Notificacion.cs` (nuevo), `AgroForm.Model/EnumClass.cs` (`OrigenRegistroClima`, `TipoNotificacion`) |
| Datos | `AgroForm.Data/DBContext/AppDbContext.cs` |
| Business contratos | `AgroForm.Business/Contracts/IOpenMeteoService.cs`, `OpenMeteoDto.cs`, `ILluviaAutomaticaService.cs`, `LluviaAutomaticaDto.cs`, `INotificacionService.cs`, `NotificacionDto.cs` (incluye DTOs de aviso/detalle/confirmación) |
| Business services | `AgroForm.Business/Services/OpenMeteoService.cs` (nuevo), `LluviaAutomaticaService.cs` (nuevo), `NotificacionService.cs` (nuevo), `RegistroClimaService.cs`, `ReportService.cs` (extraer DTOs/cliente Open-Meteo y verificar reportes) |
| Web controllers | `AgroForm.Web/Controllers/AutomationController.cs`, `NotificacionController.cs` (nuevo), `RegistroClimaController.cs` |
| Web modelos | `AgroForm.Web/Models/RegistroClimaVM.cs`, `NotificacionVM.cs` (nuevo) |
| Vistas/JS | `AgroForm.Web/Views/Shared/_Layout.cshtml` (campana + modal), `Views/RegistroClima/Index.cshtml`, `wwwroot/js/notificaciones.js` (nuevo), `wwwroot/js/views/registroClima.js`, opcional `Views/Campo/Index.cshtml` / `campo.js` |
| Config | `AgroForm.Web/appsettings.json` (sección `OpenMeteo` no sensible), `AgroForm.Web/Program.cs` (named HttpClient, sin API key en MVP) |
| SQL | `Script SQL/base_datos.sql`, `migracion_2026_12.sql`, `IX_indices.sql`, `rls_multitenancy.sql`, verificar `fks_compuestas.sql` |
| Tests | `AgroForm.Tests/Services/LluviaAutomaticaServiceTests.cs`, `OpenMeteoServiceTests.cs`, `NotificacionServiceTests.cs`, `AutomationControllerTests.cs`, `RegistroClimaServiceTests.cs`, `RegistroClimaControllerTests.cs`, `ControllerMassAssignmentTests.cs`, `AgroForm.Tests.Integration/RlsTests.cs` (si corresponde) |
| Docs | `docs/produccion/runbook-despliegue.md` (cron n8n y endpoint), `docs/produccion/runbook-rotacion-secretos.md` (nota de futura key Open-Meteo), `version.md` al cerrar release |

---

## 10. Fases de implementación

### Fase 1 — Esquema y modelo (base)

1. Agregar enums y propiedades nuevas a `RegistroClima` (`Origen`, `Fuente`, `ClaveExterna`, `Confirmado`); hacer `IdCampania` nullable y quitar `IEntityBaseWithCampania`.
2. Crear `Notificacion : EntityBaseWithLicencia` (aviso agrupado por licencia/usuario/fecha).
3. Actualizar `AppDbContext` (DbSet, configuraciones, índices, relaciones).
4. Actualizar `base_datos.sql`, `migracion_2026_12.sql`, `IX_indices.sql`, `rls_multitenancy.sql`.
5. Ajustar tests existentes que compilan con `RegistroClima.IdCampania` o `IEntityBaseWithCampania`; correr build/tests unitarios.

### Fase 2 — Cliente Open-Meteo y job

1. Extraer DTOs/cliente Open-Meteo compartido y configuración `OpenMeteo`; mantener funcionamiento de `ReportService`.
2. Implementar `IOpenMeteoService` con test unitario (parseo, coordenadas inválidas, error HTTP, fechas/redondeo).
3. Implementar `ILluviaAutomaticaService`/`LluviaAutomaticaService` con flujo de la sección 5 y tests unitarios (incluida creación de aviso agrupado).
4. Completar `AutomationController.ConsultarLluvia` con parámetros, validación de API key y resumen.
5. Actualizar `AutomationControllerTests` y agregar tests de service.

### Fase 3 — Manual vs automático y consultas

1. Ajustar `RegistroClimaService.CreateAsync/UpdateAsync/DeleteAsync` con regla de precedencia, conversión a manual, `Confirmado`, campos forzados y limpieza de avisos.
2. Ajustar `GetByCampaniaAsync`, `GetRegistroClimasAsync`, `GetRegistroClimasHistoricoAsync` y tests.
3. Verificar `ReportService` con registros sin campaña, automáticos y granizo; actualizar tests.
4. Tests de mass assignment y de tenancy sobre `RegistroClima`.

### Fase 4 — Avisos agrupados, mini modal y granizo

1. Implementar `NotificacionService` (crear/actualizar aviso agrupado por administradores, pendientes, detalle de aviso con ítems, confirmar lluvia con cambios y granizo, marcar leída) y `NotificacionController`.
2. Tests de service/controller y seguridad (usuario no ve/confirma aviso ajeno ni de otra licencia; API key/CSRF/roles; granizo creado/borrado; idempotencia).
3. Agregar campana/badge y modal `#modalAvisoLluvia` en `_Layout.cshtml` + `notificaciones.js`.
4. Mostrar origen/fuente/confirmado y atribución en `Views/RegistroClima/Index.cshtml`; opcional autoapertura `?editar=` y aviso de campos sin coordenadas.

### Fase 5 — Verificación, operación y cierre

1. Correr `dotnet build AgroForm.sln --nologo`.
2. Tests unitarios enfocados y luego suite completa (`dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo`).
3. Suite de integración contra SQL Server/LocalDB (aplica scripts reales, RLS, índices, FKs): `dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo`.
4. Verificación E2E estática (`npm run typecheck`, `npm run test:list` en `AgroForm.Tests.E2E`); opcional escenario smoke del modal/confirmación con credenciales.
5. Documentar en runbook el cron n8n y el uso de `OpenMeteo` free + atribución/licencia; actualizar `version.md` al cerrar release.
6. No ejecutar scripts DDL sobre bases existentes sin autorización y backup.

---

## 11. Pruebas mínimas a agregar

### `LluviaAutomaticaServiceTests`

- Campo con coordenadas, lluvia 12,4 mm → crea `RegistroClima` con `Origen = Automatico`, `Fuente = Open-Meteo`, `ClaveExterna`, `Confirmado = false`, `IdLicencia` correcta, `IdCampania` de la campaña que contiene la fecha.
- Misma situación sin campaña que contenga la fecha → crea el registro con `IdCampania = null` (requisito explícito).
- Día sin lluvia o `< 0.1 mm` → no crea registro ni aviso.
- Campo sin `Latitud`/`Longitud` → se omite sin llamar a Open-Meteo; conteo `OmitidosSinCoordenadas`.
- Existe registro manual de lluvia mismo campo/fecha → no crea ni modifica automático; conteo `OmitidosPorManual`.
- Reintento del mismo día → idempotente: no duplica registros ni avisos; si API corrige mm de un automático no confirmado, actualiza una sola fila y actualiza el mensaje del aviso.
- Automático `Confirmado == true` → el job no lo modifica ni elimina (`OmitidosConfirmados`).
- Varios campos de la misma licencia con lluvia el mismo día → **un solo** `Notificacion` por administrador (no uno por campo); mensaje con cantidad de campos; sin duplicados al reintentar.
- Backfill con `notificar=false` → crea registros sin crear avisos.
- Dos licencias con campos → cada registro/aviso queda en su licencia; un usuario de licencia A no ve nada de B; scope de sistema acotado.
- Notificaciones: solo a administradores activos de la licencia; no a `Operador` ni a usuarios de otra licencia.

### `NotificacionServiceTests` / `NotificacionControllerTests`

- `GetPendientes` devuelve avisos no leídos del usuario autenticado (y su licencia), con fecha, mensaje y cantidad de campos.
- `GetAvisoLluvia`: devuelve todos los campos llovidos del día (auto lluvia) con mm y `huboGranizo` correcto; id de aviso de otro usuario/licencia → `NOT_FOUND`/404.
- `ConfirmarLluvia` sin cambios: marca `Confirmado = true` en todos los registros de lluvia del día (siguen `Origen = Automatico`, conservan `Fuente`/`ClaveExterna`); aviso queda leído y desaparece de pendientes.
- `ConfirmarLluvia` con mm modificado: solo los modificados pasan a `Origen = Manual`, `Fuente = null`, `ClaveExterna = null`, `Confirmado = true`; los demás quedan auto confirmados.
- Granizo: marcar `huboGranizo = true` crea un único `RegistroClima` `Granizo` (mm 0, Origen Manual) por campo/fecha; no duplica si ya existía; desmarcar elimina los `Granizo` de ese campo/fecha; validar que no afecte otros campos/fechas.
- Transacción: si un ítem es inválido (mm <= 0, id de otro campo/licencia/fecha), no se aplica ningún cambio.
- `MarcarLeida`/descartar: solo aviso propio; id ajeno → 404; sin CSRF → 400 (antiforgery global).

### `RegistroClimaServiceTests` / `RegistroClimaControllerTests`

- Alta manual fuerza `Origen = Manual`, `Fuente/ClaveExterna = null`, `Confirmado = true`; intento de payload con `Origen=Automatico`/`Confirmado=false`/`IdLicencia`/`IdCampania` ajenos se ignora.
- Alta manual de lluvia sobre un automático del mismo campo/fecha convierte el registro existente a manual y no suma doble.
- Update de un automático lo convierte a manual, conserva `IdCampania` y limpia `ClaveExterna`/`Fuente`.
- Delete limpia/actualiza avisos vinculados.
- `GetByCampaniaAsync` incluye registros `IdCampania == null`; `GetRegistroClimasAsync` y `GetRegistroClimasHistoricoAsync` incluyen lluvia sin campaña dentro del rango de fechas.
- Reporte (`ReportService`) incluye lluvia automática sin campaña en acumulados/última lluvia y granizo confirmado desde modal (regresión).

### `OpenMeteoServiceTests`

- Parseo de `daily.time` + `daily.precipitation_sum` en GMT-3, redondeo, fechas futuras descartadas.
- Coordenadas inválidas/no llamar API; HTTP error/rate limit devuelve resultado controlado.

### Seguridad, arquitectura e integración

- `TenancyArchitectureTests` pasa con `Notificacion : EntityBaseWithLicencia` y `RegistroClima` con columnas nuevas.
- `RlsScript_CubreTodasLasTablasDeTenant` exige `Notificaciones` en `rls_multitenancy.sql`.
- `AgroForm.Tests.Integration`: scripts aplican sobre base descartable (base nueva y migración incremental); RLS filtra/insert/update/delete de `Notificaciones` y `RegistrosClima` por licencia; índices únicos de `ClaveExterna` y `Notificaciones` funcionan; FK compuesta con `IdCampania` nullable no rompe.
- Actualizar tests existentes de `RegistroClima` que esperaban filas null-campaña fuera de filtros o que implementaban `IEntityBaseWithCampania`.

---

## 12. Criterios de aceptación

- [ ] Correr el job (o llamar al endpoint con API key válida) para ayer crea registros de lluvia por cada campo con coordenadas y lluvia `>= 0.1 mm`, con la licencia/campaña correctas o `IdCampania = null`.
- [ ] Correr el job dos veces el mismo día no duplica registros ni avisos.
- [ ] Los campos sin coordenadas se omiten y se reportan; un error de Open-Meteo en un campo no corta el resto.
- [ ] Un registro manual del mismo campo/fecha prevalece; editar/crear manual convierte/absorbe el automático sin doble conteo en reportes/gráficos.
- [ ] La lluvia registrada sin campaña se guarda, se muestra en Clima y suma en gráficos/reportes por fecha.
- [ ] Si llueve en varios campos de la misma licencia el mismo día, cada administrador recibe **un solo aviso** que abre un mini modal con la lista de campo, fecha y mm.
- [ ] En el mini modal el usuario puede aceptar los datos (quedan automáticos confirmados y el job no los toca), modificar mm (pasa a manual) y marcar/desmarcar granizo (crea/elimina el registro `Granizo` correspondiente) todo en una sola confirmación.
- [ ] Confirmar marca leído el aviso; cerrar sin confirmar lo deja pendiente para la campana.
- [ ] Usuarios de otra licencia no ven registros ni avisos; RLS y tests de arquitectura/aislamiento pasan.
- [ ] La UI muestra origen (`Manual`/`Automático`/confirmado), fuente y atribución Open-Meteo; la vista de Clima y el modal compilan y funcionan en HTTPS.
- [ ] Scripts `base_datos.sql`, `migracion_2026_12.sql`, `IX_indices.sql` y `rls_multitenancy.sql` actualizados y validados por la suite de integración; no se ejecutó DDL sobre base existente sin autorización.
- [ ] `version.md` actualizado al cerrar el release.

---

## 13. Riesgos y decisiones abiertas

- **Licencia/costo Open-Meteo:** tier free es no comercial y CC BY 4.0; se acepta para MVP. Antes de uso comercial, migrar a plan pago con `OpenMeteo__ApiKey`/`customer-api.open-meteo.com` o cambiar de proveedor; el cliente HTTP queda abstraído.
- **Precisión:** Open-Meteo es una estimación grillada (modelos ~1-11 km), no un pluviómetro del campo; por eso el registro se marca `Automático` y el manual/confirmación del usuario tiene prioridad. No detecta granizo de forma confiable: el granizo siempre lo marca el usuario desde el modal o desde Clima.
- **Campos sin coordenadas:** no reciben lluvia automática; queda visible como aviso en Campo y en el resumen del job. A futuro se puede derivar el centro desde `CoordenadasPoligono` si falta lat/lng.
- **Backfill:** el forecast API free permite `past_days` hasta 92 días; no se promete histórico previo sin otro plan/proveedor. El endpoint debe acotar el rango y desactivar avisos por defecto en backfill.
- **Avisos agrupados:** un aviso por licencia/usuario/día; si hay varios días lluviosos pendientes habrá varios avisos (uno por día), mostrados en la campana y abriendo de a uno. Si un administrador confirma, se asume revisión de la licencia y se marcan leídos los avisos del grupo para evitar trabajo duplicado; si se prefiere estado por administrador estricto, dejar solo leída la del usuario actual.
- **Granizo desde el modal:** desmarcar elimina los `RegistroClima` `Granizo` del mismo campo/fecha, incluyendo manuales previos (la UI los mostrará marcados al abrir). Si se prefiere no borrar manuales existentes, ajustar la regla antes de implementar.
- **Volumen/rate limit:** 1 llamada por campo/día; con miles de campos conviene batch de coordenadas o caché por coordenada redondeada; monitorear 429 de Open-Meteo y evitar concurrencia alta.
- **Cambio de nullabilidad de `IdCampania`:** impacta tests y consultas existentes; hacerlo en una sola fase con tests de regresión de reportes.

### Fuera de alcance del MVP

- Lluvia por lote, medición con estación meteorológica/pluviómetro IoT, pronóstico/alertas con push, email o SMS, notificaciones en tiempo real con SignalR, backfill histórico largo, carga de lluvia automática desde otras fuentes (SMN, ERA5, NASA POWER) y sincronización con reporte de cierre de campaña.

---

## 14. Estado de implementación (cierre)

**Implementado y verificado.** Documentación de implementación, operación y pruebas: [`docs/implementacion/lluvia-automatica-2026-12.md`](../docs/implementacion/lluvia-automatica-2026-12.md).

- Build solución: **0 errores**.
- Tests unitarios: **1271/1271** en la corrida final de cierre; cobertura **100% líneas y 100% ramas** en toda la funcionalidad nueva/alcanzada (`OpenMeteoService` 192/192 y 90/90, `LluviaAutomaticaService` 320/320 y 76/76, `NotificacionService` 377/377 y 80/80, `RegistroClimaService` 236/236 y 50/50, `NotificacionController` 114/114 y 28/28, `ConsultarLluvia` 110/110 y 26/26, VMs/DTOs y líneas modificadas de `ReportService`).
- Integración SQL/RLS/EF: **16/16** (`LluviaAutomaticaSqlTests` 13 + `LluviaAutomaticaEfIntegrationTests` 3 con mapeo TINYINT, query filters/RLS/write guard, índice único EF y concurrencia real que impide pisar/borrar manuales o confirmados).
- JS/E2E: **89/89** tests Node (incluye `modalClima.test.cjs`), `tsc --noEmit` OK, 13 tests listados, **4/4** Playwright de lluvia.
- Revisión independiente en tres pasadas más una **auditoría externa independiente** posterior: 9 hallazgos (4 medios/5 bajos) corregidos y confirmados en revisión de cierre (duplicados al mover fecha/campo, tokens de concurrencia EF/TINYINT, reportes históricos, Bootstrap 5 del modal, docs/runbooks, enum inválido, valores inválidos Open-Meteo, cancelación end-to-end, código muerto).
- El árbol quedó commiteado por un agente paralelo (`5f6bfdb`); esta tarea no ejecutó commit, DDL sobre bases existentes ni despliegue.
