# Plan de cierre de deuda técnica — Fase 1 (MVP vendible)

- **Fecha:** 24 de diciembre de 2026
- **Estado:** Cerrado técnicamente el 24/12/2026 y **validado externamente el 25/12/2026 (6.ª pasada: APTO)** sin hallazgos. Quedan pendientes del owner: prueba manual en celular real y ejecución autorizada de SQL con backup en base local/staging/producción.
- **Base:** commit `4a9c415` (Fase 1 validada externamente: APTO PARA CERRAR), migración local aplicada en `.\SQLEXPRESS` / `AgroForm` con backup `AgroForm_pre_fase1_20261223.bak`.
- **Objetivo:** cerrar la deuda técnica documentada de Fase 0/Fase 1 que **no depende de credenciales ni acciones externas del owner**, dejando el código listo para UAT/staging y para iniciar Fase 2 sin arrastrar defectos conocidos.
- **Fuera de alcance:** credenciales reales MP/ARCA/WhatsApp/OpenAI/maquinaria, deploy staging/producción, dominio/INPI/redes, design partners, pago real, nuevas funcionalidades de Fase 2 (WhatsApp/IA, alertas, export contable, white label completo, maquinaria, benchmark, ganadería). Esas quedan documentadas en `docs/producto/estado-y-brechas-2026-12-24.md` y `docs/producto/hoja-de-ruta.md`.
- **Reglas:** `AGENTS.md` (Controller→Service→Repository, multi-tenancy/RLS, sin `IgnoreQueryFilters` en producción, SQL manual idempotente sin migraciones EF, CSP self-host, `TimeHelper.GetArgentinaTime()`, tests/cobertura 100% de lo nuevo/modificado, `version.md` al cerrar cada tarea). No commitear salvo pedido explícito.

---

## 1. Inventario de deuda a cerrar

| # | Deuda documentada | Evidencia actual | Impacto | Ola |
|---|---|---|---|---|
| 1 | Lock de límites de plan por proceso (`PlanLicenciaLock`) | `AgroForm.Business/Services/PlanLicenciaLock.cs` usa `SemaphoreSlim` en memoria; usado por `CampoService`, `LoteService`, `UsuarioService`, `CampaniaService` | En múltiples instancias/instancias de app el límite del plan puede excederse | **Ola 1** |
| 2 | Carrera residual en `CampaniaController.Update` | `CampaniaController.cs:122-172`: prevalidación en controller → `_service.UpdateAsync` → `_loteService.CreateRangeForCampaniaAsync`; el lock se libera entre pasos | Dos requests concurrentes podrían crear lotes por encima del cupo o dejar campaña modificada si falla el alta de lotes | **Ola 1** |
| 3 | Idempotencia multi-instancia de importación | `ImportacionService.cs:30-129`: semáforo estático por proceso (`ConfirmacionesEnCurso`) y compensación por fila sin transacción global | Dos instancias confirmando el mismo archivo pueden duplicar campos/lotes; fallo inesperado puede dejar parcialidad | **Ola 1** |
| 4 | Preview de importación no advierte límites del plan | `ImportacionService.PrevisualizarAsync` devuelve conteos del archivo pero no proyecta contra límites de `PlanLicencia` | El usuario confirma y recién ahí recibe `PLAN_LIMIT`; UX confusa | **Ola 2** |
| 5 | Comparativa entre campos sin margen configurado | `ReportService.GetComparativaCamposAsync` inicializa `MargenBrutoARS/USD = null` sin calcularlos | Reporte comparativo incompleto vs el resto de reportes con margen real/estimado | **Ola 2** |
| 6 | XLSX: primera hoja, sin fórmulas/estilos/fechas | `ImportacionService.Parser.cs:507-736`: lee relación de primera hoja; no lee `styles.xml`/fechas ni valores de fórmulas sin caché; sólo `<v>`/inline/shared | Archivos reales de Excel con fechas seriales, fórmulas cacheadas o hojas ocultas pueden dar resultados pobres o vacíos | **Ola 2** |
| 7 | KML/GeoJSON sólo polígonos simples | `ImportacionService.Parser.cs:800-818` rechaza multipolígonos y huecos; `GeoJSON` rechaza `MultiPolygon`/múltiples anillos | No se pueden importar lotes reales con multipolígono/huecos (habitual en KML/Shapefile exportado) | **Ola 2** |
| 8 | Satélite/IA sin flag de plan | `PlanLicencia` sólo tiene `PermiteMarcaAsesor`; `SateliteController` no valida capacidad del plan; no hay flag IA | No se puede segmentar satélite/IA por plan ni cupo comercial | **Ola 2** |
| 9 | PWA offline sólo altas de 5 tipos; sin edición/eliminación; foto opcional diferida | `offline-core.js` sólo `TIPOS_OPERACION` altas; backend sin persistencia de adjuntos; `Views/Offline/Index.cshtml` sin foto | Brecha frente a competidores móviles/offline y deuda explícita de Fase 0 | **Ola 3** |
| 10 | Prueba manual en celular real | Sólo tests JS/emulación; falta checklist/evidencia en dispositivo físico | No se validó UX real de campo, cámara, GPS, offline y reinstalación | **Ola 4** |

> Nota: el "flujo de pago/upgrade" ya se resolvió en Fase 1 (`/Plan/MiPlan`, Mercado Pago Suscripciones, bloqueo doble suscripción). El lock de límites y la idempotencia de importación se abordan juntos en la Ola 1.

---

## 2. Decisiones de diseño previas

1. **Lock SQL reutilizable:** crear un helper interno `DbLock`/evolución de `PlanLicenciaLock` que use `sp_getapplock` con `@LockOwner = 'Transaction'` dentro de una transacción SQL Server (reutilizando `Database.CurrentTransaction` si ya existe), y mantenga el semáforo por proceso como fallback en proveedores no relacionales (InMemory) y para reducir contención local. Recurso: `plan-licencia:{idLicencia}`, `importacion:{idLicencia}:{idCampania}`; timeout 5–10 s configurable; si no obtiene lock → error controlado `CONCURRENCY_ERROR` (mensaje “Hay otra operación en curso para esta licencia. Intentá nuevamente.”) sin filtrar detalles SQL.
2. **Orden de locks:** plan-licencia antes de escrituras de dominio; importación toma `importacion:*` y luego llama a servicios que toman `plan-licencia:*` (mismo orden en todos los caminos para evitar deadlocks). No tomar `plan-licencia` dentro de `StockService` (que usa locks de stock propios) sin revisar orden.
3. **Transacciones:** helper abre transacción si no hay una ambiente y hace commit/rollback; si ya hay `CurrentTransaction` (p. ej. importación, sync offline), reutiliza y no commitea por su cuenta. Ante excepción, rollback y propagación controlada por cada service.
4. **Importación:** la transacción abarca toda la confirmación bajo lock SQL. El comportamiento funcional actual se mantiene: filas inválidas/omitidas se informan en el resumen; filas válidas se confirman; una excepción inesperada revierte todo. La segunda confirmación concurrente o repetida debe ver los campos/lotes existentes y marcarlos `Omitida`, sin duplicar.
5. **Flags de plan (confirmado 24/12/2026):** agregar `PermiteSatelite` y `PermiteIA` a `PlanLicencia` (booleanos configurables desde SuperAdmin). Seed: Gratuito `0/0`, Premium y Asesor/Empresa `1/1`; rotular IA como “reservado Fase 2” (sin módulo IA en Fase 1). `/satelite/health` no se bloquea por plan (infraestructura/monitoreo).
6. **Foto offline (confirmado 24/12/2026):** almacenamiento MVP en SQL (`varbinary(max)` comprimido, JPEG ≤300 KB, máx. 1280 px lado mayor, 1 foto opcional por operación) en nueva entidad tenant con RLS, sin exposición pública ni en PDF/portal en esta etapa. La CSP ya admite `img-src 'self' data: blob:` para preview local; no usar `fetch` nuevo en UI (XHR/`$.ajax`/FormData).
7. **Alcance offline edición/eliminación (confirmado 24/12/2026):** editar/eliminar operaciones pendientes de la cola local y las últimas operaciones sincronizadas que `/Offline/Datos` entregue en un caché acotado y configurable: últimos 7 días y máximo 50 operaciones por tipo, de la licencia/campaña activas. Sin espejo offline completo ni resolución de conflictos con versiones. Si un endpoint devuelve 404/ya eliminada en un reintento, la cola lo trata como éxito idempotente.
8. **Fechas/números:** mantener cultura `es-AR` en UI, `InvariantCulture` en parseo XLSX/GeoJSON y `TimeHelper.GetArgentinaTime()` para auditoría.

---

## 3. Olas de ejecución

### Ola 1 — Concurrencia, locks SQL y atomicidad (prioridad máxima)

**Objetivo:** que los límites de plan y la importación sean correctos en múltiples instancias y bajo requests concurrentes.

| Tarea | Cambios | Archivos principales | Tests / aceptación |
|---|---|---|---|
| 1.1 Lock SQL de plan | Evolucionar `PlanLicenciaLock` a helper con `IUnitOfWork`/`DbContext`: `AdquirirAsync(_unitOfWork, idLicencia, ct)`; `sp_getapplock` transaccional + fallback semáforo InMemory; liberación al hacer dispose/commit; timeout controlado | `AgroForm.Business/Services/PlanLicenciaLock.cs` (o nuevo `DbLock.cs`), `CampoService.cs`, `LoteService.cs`, `UsuarioService.cs`, `CampaniaService.cs` | Unitarios InMemory existentes + nuevos de lock/timeout/error; integración SQL con dos conexiones/contextos concurrentes creando campos/lotes/usuarios sobre límite → 1 OK + 1 `PLAN_LIMIT`; sin excepciones abiertas |
| 1.2 Update atómico de campaña + lotes | Nuevo método de servicio (p. ej. `ICampaniaService.ActualizarConLotesAsync(int id, Campania entity, IReadOnlyCollection<Lote> lotes)`) que dentro de una única transacción+lock valida referencias de campo, cupo y superficies, actualiza la campaña y crea los lotes; rollback total si cualquier paso falla. `CampaniaController.Update` sólo orquesta y mapea respuesta | `CampaniaService.cs`, `ICampaniaService.cs`, `CampaniaController.cs`, tests de controller/servicio | Test unitario: límite excedido → no se modifica campaña ni se crean lotes; test integración SQL con dos updates concurrentes agregando lotes → nunca supera 10/cupo y no hay campaña huérfana; tests existentes de 0.7 verdes |
| 1.3 Confirmación de importación atómica/idempotente multi-instancia | Reemplazar semáforo estático por lock SQL `importacion:{licencia}:{campania}` + transacción que envuelva `PrepararAsync` + `ConfirmarBloqueadoAsync`; mantener semáforo sólo como fallback InMemory; conservar semántica de filas válidas/omitidas/error; eliminar/ajustar compensación manual si la transacción la hace innecesaria (mantener la limpieza de `ChangeTracker` en fallos de fila) | `ImportacionService.cs`, tests `ImportacionServiceTests`, `ImportacionIntegrationTests` | Unitarios existentes + nuevos: error inesperado revierte todo; fila inválida no revierte válidas; integración: dos services/contextos confirman el mismo archivo concurrentemente → un set de campos/lotes, el segundo devuelve omitidos; reintento secuencial → todos omitidos; sin duplicados |

**Criterio de salida Ola 1:** tests unitarios e integración verdes; locks liberados ante éxito/error/cancelación; sin cambios de comportamiento funcional visible fuera de mensajes de concurrencia; documentar contrato del lock en el resumen del archivo.

**Riesgo principal:** `sp_getapplock` dentro de transacciones anidadas/EF execution strategy. Mitigación: helper detecta `CurrentTransaction`, prueba de integración con `EnableRetryOnFailure`/transacción existente y caso de timeout.

---

### Ola 2 — Calidad de importación, reportes y capacidades de plan

| Tarea | Cambios | Archivos principales | Tests / aceptación |
|---|---|---|---|
| 2.1 Advertencia de límites en preview | Extender `ImportacionPreviewDto` con datos de proyección/plan: `ExcedeLimites`, `AdvertenciaPlan`, `PlanCodigo`, `UsoProyectado` (campos/lotes/superficie); calcular con `PlanLicenciaService` sin persistir. UI de importación muestra banner de advertencia antes de confirmar (no bloquea preview; confirmación sigue validando) | `ImportacionService.cs`, `ImportacionDto.cs`, `ImportacionController.cs`, `Views/Importacion/Index.cshtml` (si aplica), `wwwroot/js/views/importacion*.js` | Unitarios service con plan Gratuito: archivo que excede 1 campo/10 lotes/200 ha → preview `ExcedeLimites=true` y mensaje; archivo válido → false; JS tests renderizado/XSS; integración con límites reales |
| 2.2 XLSX robusto (fórmulas cacheadas, estilos/fechas, hoja visible) | Parsear `xl/styles.xml` (numFmtId built-in/custom de fecha), `workbookPr date1904`, elegir primera hoja visible (fallback primera); leer valor cacheado `<v>` de celdas con fórmula; si fórmula sin caché → error de fila claro; manejar booleanos/errores; mantener límites de tamaño/filas/columnas y seguridad XML | `ImportacionService.Parser.cs`, tests nuevos | Tests unitarios con XLSX generado en memoria: fecha serial estilo fecha, fórmula con `<v>` cacheado, fórmula sin caché, hoja oculta primera + visible segunda, booleano; archivo inválido sigue `FORMATO_INVALIDO` |
| 2.3 KML/GeoJSON multipolígono y huecos | Extender parser/`PoligonoImportado` para `MultiGeometry`/múltiples `Polygon` en KML y `MultiPolygon`/múltiples anillos en GeoJSON; validar anillos (≥3 puntos, cerrados, rango, área neta outer−holes >0 y ≤máxima); GeoJSON canónico `Polygon`/`MultiPolygon` en `LoteGeometria.GeometriaOriginal`; `Campo.CoordenadasPoligono` conserva el anillo exterior del polígono más grande por compatibilidad; centro/bounds sobre anillos exteriores | `ImportacionService.Parser.cs`, tests, `ImportacionGeoJson_ConPoligono_GuardaGeometriaYRespetaRls` ampliado | Unitarios KML/GeoJSON: MultiPolygon de 2 partes, Polygon con hueco (área neta), hueco inválido/área≤0, multipolígono >máximo; integración confirmando geometría completa y RLS; tests existentes simples verdes |
| 2.4 Margen en comparativa entre campos | Calcular `MargenBrutoARS/USD` en `GetComparativaCamposAsync` con `PrecioGrano` configurado por (campaña, cultivo) y `Precio configurado/rendimiento total`: `IngresoEstimado = RendimientoTotalTon * PrecioToneladaARS/USD`, `Margen = Ingreso - CostoTotal`; si falta rendimiento o precio → null + `MargenDisponible=false`/`MensajeMargen`; reutilizar helper/consulta de `ReportService` para consistencia. UI/Excel de comparativa muestra columnas de margen o aviso | `ReportService.cs`, `ReportesDto.cs`, `wwwroot/js/views/reporteComparativa.js`, vista comparativa | Unitarios: con precio configurado calcula ARS/USD; sin precio/rendimiento queda null con mensaje; filtro campaña/cultivo correcto; JS tests columnas/formatos; integración con `PrecioGrano` real si aplica |
| 2.5 Flags de plan satélite/IA | Agregar `PermiteSatelite`/`PermiteIA` a `PlanLicencia`, DTO/VM, `PlanLicenciaService` (alta/edición/auditoría/info), `PlanCapacidades` (`PermiteSateliteAsync`/`PermiteIAAsync` con fallback legacy `!EsPlanGratuito` y fail-closed si no existe licencia), `PlanAdmin` UI; SQL `base_datos.sql` y `migracion_2026_12.sql` (columnas idempotentes + seed/backfill) y grants/RLS no requieren cambio (tabla global existente); `SateliteController`: bloquear endpoints de datos/actualización (no `/satelite/health` ni healthcheck de infraestructura) con error controlado `PLAN_LIMIT`/403 cuando plan no permite; `PermiteIA` reservado | `PlanLicencia.cs`, `PlanLicenciaDto.cs`, `PlanLicenciaVM.cs`, `PlanLicenciaService.cs`, `PlanCapacidades.cs`, `SateliteController.cs`, `wwwroot/js/views/planAdmin.js`, `Views/Plan/Index.cshtml`, SQL, mappers (`SuscripcionMercadoPagoService`/`SuperAdminPanelService` si exponen plan) | Unitarios: plan con/sin flag, fallback legacy, contrato `SateliteController` (403/PLAN_LIMIT con licencia sin satélite, OK con plan que permite, health sigue público/rate-limited); JS planAdmin; integración SQL columnas/seed/grants; tests de seguridad de rutas verdes |

**Criterio de salida Ola 2:** importación más tolerante y con advertencia preventiva; comparativa con margen consistente; satélite/IA segmentables por plan; cobertura 100% del código nuevo/modificado.

---

### Ola 3 — PWA offline: edición/eliminación y foto opcional

> Alcance grande (3–5 días); si el owner prefiere recortar, se puede entregar primero 3.1 (edición/eliminación) y dejar 3.2 (foto) para el inicio de Fase 2. El plan asume ambas para cerrar la deuda documentada.

| Tarea | Cambios | Archivos principales | Tests / aceptación |
|---|---|---|---|
| 3.1 Edición/eliminación offline | Cola offline v2: tipos `crear`/`actualizar`/`eliminar`; editar/eliminar pendientes locales y operaciones recientes cacheadas; endpoints existentes de Update/Delete de Actividad/Gasto con token CSRF y clave de idempotencia/dedupe en sync; reintentos ordenados; conflicto/404/419 → estado de cola claro; limpieza por logout/identidad offline; no romper cola v1 (migración/limpieza) | `wwwroot/js/views/offline-core.js`, `offline.js`, `Views/Offline/Index.cshtml`, `OfflineController.cs`, endpoints Actividad/Gasto, tests JS y unit/integration | JS tests: encolar edición/eliminación, orden, reintento idempotente, logout limpia, identidad cruzada fail-closed; unit/integration update/delete idempotentes y autorización; sin `fetch`/`innerHTML`/inline/CSP rota; prueba manual/emulación móvil |
| 3.2 Foto opcional offline | Input `capture=environment`/archivo; compresión canvas a JPEG ≤300 KB/1280 px; guardar Blob en IndexedDB; subir por FormData/XHR (no fetch) tras crear la operación (si falla la foto, la operación no se duplica; reintento independiente); backend: entidad tenant `AdjuntoOperacion` (IdLicencia, tipo/entidad, nombre, content type, tamaño, contenido varbinary(max), auditoría), endpoint upload/download/delete autenticado con CSRF, límite de tamaño/tipo, RLS estricta, SQL en `base_datos.sql`, `migracion_2026_12.sql`, `IX_indices.sql`/`fks`/`rls_multitenancy.sql` según corresponda; visualización mínima en detalle de labor/gasto | `AgroForm.Model/AdjuntoOperacion.cs` (nuevo), `AppDbContext.cs`, servicios/contracts/controllers, `Script SQL/*`, `offline*.js`, vistas detalle/offline, `appsettings.example.json` (límite configurable) | Unitarios servicio/controller (tamaño/tipo/permisos/RLS/404 ajeno); integración SQL/RLS subida/descarga/borrado; JS compresión/cola/foto fallida/CSP (`img-src blob:` ya permitido); `security-static` 6/6; nada público por defecto |
| 3.3 Caché reciente para editar online-offline | `/Offline/Datos` devuelve últimas operaciones editables (configurable, datos mínimos) y el JS las muestra/edita/elimina; no cachear respuestas JSON autenticadas en Service Worker (respetar política de Fase 0) | `OfflineController.cs`, DTOs offline, `offline.js`/vista | Tests JS con dataset inyectado; unit/integration separación por licencia/campaña; sin filtrar datos ajenos |

**Criterio de salida Ola 3:** flujo offline completo (altas + edición/baja + foto opcional) probado en Chromium/emulación móvil y checklist manual en celular real documentado; cola sobrevive recarga/cierre; logout limpia datos; RLS/CSRF/CSP intactos.

---

### Ola 4 — Cierre, documentación y validación

1. **SQL scripts idempotentes:** actualizar `Script SQL/base_datos.sql`, `migracion_2026_12.sql`; agregar tabla `AdjuntoOperacion` con grants y RLS en `rls_multitenancy.sql`, índices en `IX_indices.sql`, FKs en `fks_compuestas.sql` si aplica. Probar en base descartable (integración) y re-ejecutar sobre la base local `AgroForm` con backup previo (`sqlcmd -I`); no ejecutar `base_datos.sql` sobre base existente.
2. **Contratos de arquitectura/tenancy:** toda entidad nueva declara `ITenantEntity`/`IGlobalEntity`; verificar tests de contrato de `AgroForm.Tests/Security/`.
3. **Documentación:** actualizar `version.md` (entrada nueva al inicio con fecha, cambios, archivos, verificación), `docs/producto/implementacion-fase-1-2026-12-23.md` (sección cierre de deuda), `docs/producto/estado-y-brechas-2026-12-24.md` (marcar deuda cerrada y brechas restantes), `docs/producto/hoja-de-ruta.md` (estado), `plans/plan-fase-1-2026-12-23.md` (referencia al cierre).
4. **Verificación completa:**
   - `dotnet build AgroForm.sln --nologo` → 0 errores.
   - `dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo` (repetir al menos 3 veces por antecedente de flakiness; debe ser estable).
   - `dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo` (incluye tests SQL/RLS concurrentes nuevos).
   - `cd AgroForm.Tests.E2E; npm run test:js; npm run typecheck; node scripts/generate-landing-pricing.cjs --check; npx playwright test tests/security-static.spec.ts`.
   - Cobertura coverlet nuevo reporte: 100% líneas/ramas de todo lo nuevo/modificado; actualizar cifras honestas en docs.
5. **Prueba manual en celular real:** checklist en `docs/producto/`/`version.md`: abrir PWA, instalar, modo avión, alta/edición/eliminación de labores y gasto, foto, sync, reintento sin duplicados, cerrar sesión y verificar limpieza/aislamiento; medir tiempo de carga < 60 s. Si no hay dispositivo disponible al cerrar código, dejar estado “pendiente de prueba manual en dispositivo” explícito y no declarar el ítem cerrado.
6. **Validación externa independiente:** lanzar agente validador nuevo (contexto nuevo, solo lectura) sobre el diff de cierre de deuda; corregir hallazgos hasta veredicto **APTO**. No commitear salvo pedido explícito.

---

## 4. Orden recomendado y estimación

| Orden | Ola | Depende de | Esfuerzo indicativo (1 dev) | Paralelizable |
|---|---|---|---|---|
| 1 | Ola 1 — locks/atomicidad/importación | — | 2–3 días | Backend; tests integración en paralelo |
| 2 | Ola 2 — importación/reportes/flags | Ola 1 (lock helper/transacciones) | 2–3 días | 2.2/2.3 parser y 2.4 reporte/2.5 flags en paralelo con archivos disjuntos |
| 3 | Ola 3 — PWA offline edición/foto | Ola 1 (helper transaccional) y decisión foto SQL | 3–5 días | Backend adjuntos + frontend offline en paralelo |
| 4 | Ola 4 — SQL/docs/UAT/validación | Olas 1–3 | 1–2 días | Verificación externa al final |

**Esfuerzo total indicativo:** 8–12 días de desarrollo con 1 dev (o ~5–7 días reales con backend/frontend en paralelo y revisión), más prueba manual en dispositivo y validación externa.

---

## 5. Archivos y áreas que se tocarán (mapa rápido)

- **Backend servicios:** `PlanLicenciaLock.cs` (o `DbLock.cs`), `CampoService.cs`, `LoteService.cs`, `UsuarioService.cs`, `CampaniaService.cs`, `ICampaniaService.cs`, `ImportacionService.cs`, `ImportacionService.Parser.cs`, `ReportService.cs`, `PlanLicenciaService.cs`, `PlanCapacidades.cs`, `SateliteController.cs`, `OfflineController.cs`, nuevos servicios/DTOS de adjuntos.
- **Modelo/Data:** `PlanLicencia.cs`, `PlanLicenciaDto.cs`, `PlanLicenciaVM.cs`, `ReportesDto.cs`, `ImportacionDto.cs`, nuevo `AdjuntoOperacion.cs`, `AppDbContext.cs`.
- **Web/JS/Vistas:** `CampaniaController.cs`, `ImportacionController.cs`, `PlanController.cs`/`Views/Plan/*`, `planAdmin.js`, `reporteComparativa.js`, `importacion*.js`, `offline-core.js`, `offline.js`, `Views/Offline/Index.cshtml`, vistas de detalle con adjunto.
- **SQL:** `Script SQL/base_datos.sql`, `migracion_2026_12.sql`, `IX_indices.sql`, `fks_compuestas.sql`, `rls_multitenancy.sql`.
- **Tests:** unitarios (`CampaniaServiceTests`, `CampaniaControllerTests`, `ImportacionServiceTests`, `ReportServiceTests`, `PlanLicencia*`, `PlanCapacidadesTests`, `SateliteControllerSecurityTests`, `OfflineControllerTests`, nuevos adjuntos), integración (`ImportacionIntegrationTests`, `PlanGratisIntegrationTests`, nuevos concurrencia/locks/adjuntos), JS (`offline*.test.cjs`, `importacion*`, `reporteComparativa`, `planAdmin`), E2E estáticos.
- **Docs:** `version.md`, `docs/producto/implementacion-fase-1-2026-12-23.md`, `docs/producto/estado-y-brechas-2026-12-24.md`, `docs/producto/hoja-de-ruta.md`, `plans/plan-fase-1-2026-12-23.md`, este plan.

---

## 6. Riesgos y mitigaciones

| Riesgo | Mitigación |
|---|---|
| Deadlocks/timeout por locks SQL en transacciones anidadas | Orden fijo de locks, reutilizar `CurrentTransaction`, timeout corto configurable, tests de concurrencia con dos contextos y reintentos |
| La importación parcial cambia de comportamiento | Fijar semántica en tests: filas con error no revierten válidas; excepción inesperada sí revierte todo; resumen con contadores exactos |
| Subida de fotos en SQL aumenta tamaño de base/backups | Compresión cliente, límite duro servidor (tamaño/tipo), retención/borrado al eliminar operación o por configuración; documentar impacto en backup |
| Nuevo flujo offline rompe CSP/CSRF/aislamiento | Sin `fetch`, XHR/FormData con `X-CSRF-TOKEN`, pruebas `security-static`, limpieza por identidad/logout, RLS en tabla nueva |
| RLS/grants olvidados en tabla nueva | Checklist SQL (`base_datos`, `migracion`, `rls`, grants, índices, FKs) + tests de contrato/integración SQL |
| Flakiness de suite (antecedente Mapster) | `TestMapsterSetup` se mantiene; correr suite completa repetida y filtrada en cada ola |
| Decisiones de producto abiertas (flags Gratuito, foto) | Dejar defaults seguros y documentar decisión del owner antes de Ola 2.5/3; no bloquear Olas 1–2 |

---

## 7. Definición de “Fase 1 con deuda técnica cerrada”

- [x] Todos los ítems 1–9 del inventario implementados y cubiertos por tests.
- [x] Build 0 errores; unitarios/integración/JS/typecheck/landing/security-static verdes y suite unitaria estable en corridas repetidas.
- [x] Cobertura focalizada verificada en la lógica nueva/modificada con ramas relacionales/transaccionales cubiertas por integración; ramas no cubiertas documentadas (lote sin superficie en `CampaniaService`, defensiva `tipo != origen` en `CopiarPropiedadesEditables`, ramas preexistentes de `SateliteController`/`ActividadController` y llaves de cierre); sin `IgnoreQueryFilters` nuevo en producción ni secretos/CDNs.
- [x] Scripts SQL actualizados y probados en base descartable (integración 157/157); migración en base local existente no ejecutada en esta etapa (pendiente de autorización/backup; staging/producción sigue pendiente del owner).
- [x] Documentación (`version.md`, implementación, estado/brechas, hoja de ruta) actualizada con verificación real.
- [ ] Checklist de prueba manual en celular real ejecutado o explícitamente marcado como pendiente con responsable. **Estado:** pendiente de prueba manual en dispositivo físico (sin dispositivo disponible al cerrar código); checklist dejar en `docs/producto/estado-y-brechas-2026-12-24.md`/`version.md`.
- [x] Validación externa independiente con veredicto **APTO**. **Estado:** 1.ª pasada NO APTO (2 altos, 2 medios, 4 bajos) corregida; 2.ª pasada NO APTO (1 medio M1, 1 bajo B1) corregida; 3.ª pasada NO APTO (1 bloqueante transacciones con retry, 1 alto, 1 medio, 4 bajos) corregida; 4.ª pasada NO APTO (1 medio SW cache, 1 bajo Id en reintentos de lock) corregida; 5.ª pasada NO APTO (1 medio carrera de tests de importación, 2 bajos: adjunto de compra y foto tardía) corregida; **6.ª pasada (25/12/2026): APTO para cerrar la deuda técnica de Fase 1, sin hallazgos**. Veredicto registrado en `version.md`.

---

## 8. Resultado de ejecución (24/12/2026)

- **Ola 1:** `PlanLicenciaLock` con `sp_getapplock` transaccional + fallback InMemory; `CampaniaService.ActualizarConLotesAsync` atómico; `ImportacionService` con lock SQL y transacción completa. Tests nuevos `PlanLicenciaLockTests`, `CampaniaAtomicUpdateTests`, `ImportacionAtomicidadTests` e integración `LimitesConcurrenciaIntegrationTests`.
- **Ola 2:** preview de importación con proyección de límites/aviso (`ImportacionPreviewLimitesTests` + integración); parser XLSX/KML/GeoJSON robusto (`ImportacionParserXlsxTests`, `ImportacionParserGeometriaTests`, `ImportacionParserIntegrationTests`); margen en comparativa (`ReportServiceComparativaMargenTests` + JS); flags satélite/IA (unidad/integración/JS).
- **Ola 3:** `AdjuntoOperacion` + endpoints/CSRF/RLS/índices; cola offline v2 edición/eliminación + recientes; foto canvas/IndexedDB/XHR; visor mínimo; tests `AdjuntoOperacionServiceTests`, `AdjuntoControllerTests`, `OfflineRecentServiceTests`, `ActividadEliminarServiceTests`, integración `AdjuntoOperacionIntegrationTests`, `OfflineRecientesIntegrationTests`, `ActividadEliminarIntegrationTests` y JS `offline-v2.test.cjs`/suites ampliadas.
- **Verificación real (post-correcciones 5.ª validación externa):** build 0 errores/0 advertencias; unitarios 3167/3167 (3 corridas aisladas); integración 157/157 (2 corridas, incluye `TransaccionesRetryIntegrationTests` 11/11 con `EnableRetryOnFailure` y borrado de adjunto de compra); JS 646/646; typecheck/landing/security-static OK; cobertura `TestResults/coverage-final6` y `TestResults/coverage-integration6` con cobertura focalizada verificada en lo nuevo/modificado (global unitaria 82,93% líneas / 71,28% ramas; ramas no cubiertas documentadas). Correcciones 1.ª pasada: stock en recientes offline, rollback total de importación, edición de `crear` sincronizado como `actualizar`, borrado de adjuntos al eliminar operaciones, límites/dimensiones JPEG en servidor, timeout de lock configurable y documentación de cobertura honesta. Correcciones 2.ª pasada: M1 preservación de `IdCicloCultivo` en Siembra (backend + fallback frontend) y B1 error de plan satelital → 503 en vez de 403. Correcciones 3.ª pasada: `EfTransactionHelper` con `ExecutionStrategy` en gastos/labores/stock/compras (retry EF), validación de alta labor → 400, UI satelital por plan, timeout del semáforo, doc competitiva/cobertura. Correcciones 4.ª pasada: SW cache v4, reseteo de Id por intento en altas bajo lock. Correcciones 5.ª pasada: colección serial de `ImportacionParserGeometriaTests`, borrado de adjuntos del gasto al eliminar compra, invalidación de compresión de foto pendiente al cambiar/cancelar edición. **6.ª pasada externa (25/12/2026): APTO sin hallazgos**; validador ejecutó build, 108/108 importación, 5/5 test de lock paralelo, unitarios 3167/3167 ×3, integración 157/157 ×2, JS 646/646 y revisó cobertura/docs sin regresiones.
- **Pendiente del owner:** prueba manual en celular real; aplicar scripts SQL en base local existente/staging/producción con backup y autorización; credenciales reales y deploy fuera de alcance.
