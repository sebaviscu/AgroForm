# Implementación Fase 0 — Ola 3 (sub-etapa 0.3): PWA móvil/offline

- **Fecha:** 22 de diciembre de 2026
- **Alcance:** página mobile-first `/Offline/Index`, cola persistente offline, sincronización idempotente con endpoints existentes, Service Worker con precache/fallback, GPS opcional y bootstrap de datos.
- **Plan marco:** `plans/plan-fase-0-2026-12.md` (sección 5).
- **Método:** subagentes backend y frontend en paralelo con archivos disjuntos, integración del orquestador (menú, `Permissions-Policy geolocation=(self)`), revisión independiente con `agroform-reviewer` en dos pasadas (3 altos + 3 medios + 3 bajos corregidos).
- **Estado:** implementado, revisado y verificado; sin deploy ni DDL sobre bases existentes.

## Decisiones y funcionamiento

### Captura offline
- `/Offline/Index` es una vista **standalone `Layout = null`** sin datos de usuario ni token antiforgery, cacheable por el Service Worker sin filtrar información entre cuentas. Carga jQuery/Bootstrap/Phosphor/CSS self-host y scripts versionados; sin inline/`on*`/CDN/`fetch` en JS de UI.
- Formularios para **Siembra, Pulverización, Fertilización, Cosecha y Gasto** con selects de lotes/cultivos/catálogos desde `/Offline/Datos`, costo ARS/USD, observación y **GPS opcional** (`navigator.geolocation`; coordenadas agregadas a la observación; `Permissions-Policy: geolocation=(self)`). La **foto opcional** queda documentada como iteración posterior (el backend actual no persiste adjuntos).
- Cola persistente en **IndexedDB** (`agroform-offline`) con fallback a **localStorage**; cada ítem guarda `claveIdempotencia` (GUID), tipo, payload, estado, error, `idLicencia`, `idUsuario` e **`idCampania`**. Mutaciones de cola atómicas en una única transacción IndexedDB `readwrite` (con Web Locks/fallback localStorage) para evitar pérdida entre pestañas; los errores de cuota/escritura se propagan al usuario.
- Sincronización secuencial con jQuery `$.ajax` contra:
  - `POST /Actividad/CrearLabor` (`ActividadRapidaVM` + `claveIdempotencia` + `datosEspecificos` con IDs de unidades).
  - `POST /Gasto/Create` (`GastoVM` + `claveIdempotencia`).
- Respuesta `success:true` (incluido duplicado idempotente) elimina el ítem; `400`/`success:false` lo marca error con mensaje y no reintenta automáticamente; red/timeout/5xx/401/403 mantiene pendiente y detiene el lote. Antes de sincronizar refresca `/Offline/Datos` (contexto y **CSRF token en memoria**, nunca persistido); si el contexto/identidad/campaña no coincide, bloquea/limpia.
- Bootstrap cacheado se usa **solo** ante red/offline/5xx; `success:false`/4xx/401/403/redirección a login invalida caché, oculta el formulario y muestra el motivo. `idCampania` se valida en cola/sync; cambio de campaña/usuario/licencia limpia cola/caché.
- Fecha por defecto con `fechaServidor` o zona `America/Argentina/Buenos_Aires` (`Intl.DateTimeFormat`).

### Idempotencia y backend
- Nueva entidad/tabla `OperacionesIdempotentes` (`OperacionIdempotente : EntityBaseWithLicencia`): `ClaveIdempotencia` (64), `Tipo` (`Labor`/`Gasto`), `IdResultado`, `Fecha`; índice único `UX_OperacionesIdempotentes_IdLicencia_Tipo_ClaveIdempotencia (IdLicencia, Tipo, ClaveIdempotencia)` + índice por licencia; FK a `Licencias`; RLS `FILTER` + `BLOCK` INSERT/UPDATE/DELETE; scripts `base_datos.sql`, `migracion_2026_12.sql` (idempotente, elimina índice viejo si existe), `IX_indices.sql`, `rls_multitenancy.sql`.
- `OperacionIdempotenteService.EjecutarConIdempotenciaAsync<T>`: transacción EF única con `Database.CreateExecutionStrategy()`; **reclama/inserta primero la clave** dentro de la transacción (el índice único resuelve carreras multi-instancia), ejecuta la creación de la labor/gasto en la misma transacción, actualiza `IdResultado` y commitea. Si la clave existe/colisiona → rollback y `Success` con `YaSincronizada=true` sin crear; si falla cualquier paso → rollback completo y error (nunca success). En InMemory deshace el reclamo explícitamente. Sin lock estático intra-proceso.
- `ActividadController.CrearLabor` y `GastoController.Create`: clave opcional `null` mantiene flujo actual; `""`/espacios → `VALIDATION_ERROR`/400; validan campaña activa no `Finalizada`/`Cancelada`; `CrearLabor` valida lote y ciclo en licencia/campaña activas y unidades permitidas por tipo/campo (`CamposLaborUnidad`/`GetConfigUnidadesAsync`).
- `OfflineController` (`Administrador`/`SuperAdmin`): `GET /Offline/Index` y `GET /Offline/Datos` con `GenericResponse` (`idLicencia`, `idUsuario`, `campania`, `lotes` con ciclo/cultivo activo, `cultivos`, `operaciones` con IDs/catálogos, `fechaServidor`, `esDolarDefault`, `unidades` con `{id,nombre,sigla}` y `dosisPulverizacion`/`dosisFertilizacion` separadas, `csrfToken`); `Cache-Control: no-store`, `Pragma: no-cache`; rechaza campaña `Finalizada`/`Cancelada`; no expone datos de otra licencia. Fija la cookie no sensible `rindecampo_offline_identity` con la identidad efectiva (`IUserContext`); `AccessController.Login` también la fija y `Logout` la elimina junto con `Clear-Site-Data` (solo logout, para conservar la cola del mismo usuario al re-login).

### Service Worker y limpieza
- `wwwroot/sw.js` + `offline-sw-core.js` (UMD): precache de estáticos propios; cache-first para estáticos same-origin; network-first para navegaciones same-origin con fallback a `/Offline/Index` cacheado (HTML genérico); no cachea POST, `/Offline/Datos`, JSON autenticados ni otras páginas privadas; limpia cachés viejas y por mensaje `LIMPIAR_CACHE_OFFLINE`; `skipWaiting`/`clients.claim`. `manifest.json` usa `start_url=/Home/Index` y la vista offline incluye enlace “Volver al panel”.
- Logout: `layout.js` intercepta `#logoutForm` y cualquier `form[action*="/Access/Logout"]` (incluye Administrador), limpia localStorage `agroform-offline*`, Cache Storage `agroform-offline-*` e IndexedDB (con timeout/onblocked para no colgar el logout), avisa al SW y envía el formulario; `Clear-Site-Data` como segunda barrera; `offline.js` escucha `storage` para limpiar UI en otras pestañas. Al cargar páginas autenticadas, `layout.js` actualiza la cookie de identidad y limpia si difiere de la identidad offline almacenada; `offline.js` falla cerrado si falta la cookie actual o limpia si es de otra cuenta/campaña.
- `MenuLateral`: enlace **Carga offline** solo visible para Administrador/SuperAdmin.

## Archivos nuevos
- Backend: `AgroForm.Model/OperacionIdempotente.cs`; `AgroForm.Business/Contracts/{IOperacionIdempotenteService,OperacionIdempotenteDto,OfflineDatosDto}.cs`; `AgroForm.Business/Services/OperacionIdempotenteService.cs`; `AgroForm.Web/Models/OfflineDatosVM.cs`; `AgroForm.Web/Controllers/OfflineController.cs`; tests `AgroForm.Tests/Services/{OperacionIdempotenteServiceTests,OfflineControllerTests,ActividadControllerIdempotenciaTests,GastoControllerIdempotenciaTests}.cs`; `AgroForm.Tests.Integration/{OperacionIdempotenteIntegrationTests,OfflineDatosIntegrationTests}.cs`.
- Frontend: `AgroForm.Web/Views/Offline/Index.cshtml`; `AgroForm.Web/wwwroot/css/offline.css`; `AgroForm.Web/wwwroot/js/views/{offline-core,offline-sw-core,offline}.js`; tests `AgroForm.Tests.E2E/js-tests/{offline-core,offline-sw,offline-view,offline-logout}.test.cjs`.

## Archivos modificados
- Backend/SQL: `AppDbContext.cs`, `Script SQL/{base_datos,migracion_2026_12,IX_indices,rls_multitenancy}.sql`, `ActividadController.cs`, `GastoController.cs`, `AccessController.cs`, `Models/IndexVM/ActividadRapidaVM.cs`, `Models/GastoVM.cs`, `ServiceTestBase.cs`, `ActividadControllerTests.cs`, `GastoControllerTests.cs`, `AccessControllerLoginTests.cs`, `WriteAuthorizationMatrixTests.cs`.
- Frontend/integración: `wwwroot/sw.js`, `wwwroot/js/layout.js`, `Views/Shared/Components/MenuLateral/Default.cshtml`, `SecurityHeadersPolicy.cs` (`geolocation=(self)`), `SecurityHeadersPolicyTests.cs`.

## Revisión independiente (`agroform-reviewer`)

- **1.ª pasada:** 3 Altos + 3 Medios + 2 Bajos.
  - Alto: idempotencia no atómica / lock intra-proceso → corregido con transacción + reclamo previo + índice único.
  - Alto: caché SW/datos offline sobrevivían al logout y se mostraban a otra cuenta → corregido con vista standalone sin datos de usuario/token, CSRF en memoria, limpieza JS/SW y (tras validación externa) cookie de identidad offline + `Clear-Site-Data` solo en logout.
  - Alto: cola sin `idCampania` y `/Offline/Datos` aceptaba campaña finalizada/cancelada → corregido en backend y frontend.
  - Medios/Bajos: unicidad por `Tipo`; unidades faltantes; persistencia concurrente/errores de cuota; fecha Argentina; enlace de menú por rol.
- **2.ª pasada:** Altos resueltos; residuales Medios/Bajos corregidos:
  - Unidades: `dosisPulverizacion` vs `dosisFertilizacion`, nombres/siglas reales, fallback volumen Lt/Ha.
  - `/Offline/Datos` con rechazo de negocio/4xx ya no reactiva bootstrap viejo.
  - Limpieza en logout de Administrador, IndexedDB bloqueada y relogin (en la 2.ª validación externa se quitó `Clear-Site-Data` del login para conservar la cola del mismo usuario y se agregó cookie/limpieza por identidad para evitar fugas entre cuentas).
  - Cola multi-pestaña atómica (transacción IndexedDB/Web Locks).
  - Clave solo-espacios rechazada; validación de unidades permitidas por campo/tipo.
  - Test de integración real de `/Offline/Datos` (SQL/EF/RLS, aislamiento, unidades, headers, campaña cerrada).

## Verificación

- Backend (reportado): `dotnet build` 0 errores; unitarios **1861/1861**; integración **86/86**; JS **375/375**; cobertura 100% del código nuevo/modificado (`OperacionIdempotenteService`, `OfflineController`, `GastoController`, bloque nuevo de `ActividadController`, `AccessController`, DTOs/VMs).
- Frontend (reportado): JS **375/375**; cobertura **100% líneas/ramas/funciones** en `offline-core.js`, `offline-sw-core.js` y `offline.js`; typecheck OK; `security-static.spec.ts` 6/6; build web 0 errores.
- Orquestador: build **0 errores**; integración **86/86**; JS **375/375**; typecheck y `security-static.spec.ts` 6/6; suite unitaria completa **1867/1868** con 1 fallo ajeno en `SateliteControllerSecurityTests.ActualizarApi_SinServicioDeApiKeys_DevuelveUnauthorizedFailClosed` por cambios concurrentes de API keys (fuera de esta ola); focalizados de 0.3 verdes.

## Deuda/pendientes

- **Foto opcional** diferida (requiere soporte backend de adjuntos).
- **Prueba manual en navegador/celular real** (cargar sin señal y sincronizar en <60 s) pendiente para beta/0.8; la lógica se cubrió con tests JS/VM, integración y build.
- La sincronización offline cubre 5 tipos (siembra, pulverización, fertilización, cosecha, gasto); no incluye edición/eliminación offline ni otros tipos de labor.
- No se ejecutó DDL sobre bases existentes ni deploy.
