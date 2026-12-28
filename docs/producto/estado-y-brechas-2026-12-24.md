# Estado del producto y brechas competitivas — RindeCampo

- **Fecha de corte:** 24 de diciembre de 2026
- **Producto:** `AgroForm` en el repositorio; nombre comercial **RindeCampo**.
- **Propósito:** dejar una foto completa y consultable del avance real (Fase 0 y Fase 1), la posición frente a la competencia y lo que falta priorizado, para revisar en el futuro sin depender del historial de conversación.
- **Fuentes:** `docs/producto/hoja-de-ruta.md`, `docs/producto/analisis-competitivo-y-estrategia.md` (relevamiento de competidores del 21/12/2026), `docs/producto/implementacion-fase-0-2026-12-22.md`, `docs/producto/implementacion-fase-1-2026-12-23.md`, `plans/plan-fase-0-2026-12.md`, `plans/plan-fase-1-2026-12-23.md`, `version.md`.
- **Nota sobre competidores:** precios, funcionalidades y sitios cambian rápido. Los datos de terceros son del relevamiento del 21/12/2026; verificar la fuente original antes de una decisión comercial. "No declarado" no implica que no exista en un plan superior.
- **Actualización 28/12/2026:** el estado de Fase 2 y el cierre de desarrollo están en `docs/producto/implementacion-fase-2-2026-12-26.md` y `version.md` (B5 marca por cliente, B6 branding de emails y F5 órdenes de trabajo completas cerrados; SQL/RLS en 65 FILTER / 195 BLOCK). Este archivo conserva la foto de brechas al 24/12/2026; los pendientes vigentes son externos/owner (Ola 0, D3, F2/F3/F4/F6, UAT y validación externa APTO).

---

## 1. Dónde estamos al 24/12/2026

- **Fase 1 — MVP vendible: implementada y cerrada técnicamente.** Olas 1–5 desarrolladas, 6.ª validación externa independiente **APTO PARA CERRAR**, commit `4a9c415`. Migración local aplicada en `.\SQLEXPRESS` / base `AgroForm` con backup previo (`AgroForm_pre_fase1_20261223.bak`).
- **Fase 0 — cerrada técnicamente y validada externamente (APTO)**, con pendientes exclusivos del owner/operación: P0.1 (rotación/purga de secretos históricos y key ring), staging/producción con HTTPS, backups y monitoreo, UAT, dominio/INPI/redes, email verificado, design partners y validación comercial.
- **Fase 2 — planificada; implementación incremental iniciada el 26/12/2026.** Plan operativo y checklist de paridad competitiva en `plans/plan-fase-2-2026-12-25.md` (creado el 25/12/2026): olas 0–7 para cubrir captura WhatsApp/voz/foto+IA, alertas proactivas/push, órdenes de trabajo/contratistas/SENASA, integraciones/export contable/ARCA, white label/cartera/portal productor/roles y operación de lanzamiento. Detalle de lo implementado y pendientes en `docs/producto/implementacion-fase-2-2026-12-26.md`. La ventana comercial fuerte es la pre-siembra de la campaña 2027/28 (abril–julio de 2027). El producto ya es una base vendible; faltan la validación operativa/comercial y cerrar el P0 de Fase 2 (Ola 0, portal productor/roles/branding visual, XLSX/PDF, integraciones API y validación externa).
- **Deuda de producto que sigue abierta:** captura por WhatsApp/audio/foto con IA, alertas proactivas, integraciones de maquinaria/precisión, exportación contable/ARCA selectiva, white label completo y PWA con push/notificaciones (la edición/eliminación offline y la foto opcional en operaciones quedaron cerradas en el cierre de deuda técnica del 24/12/2026, pendiente sólo prueba manual en dispositivo físico).
- **Deliberadamente fuera de foco inicial:** ERP contable/administrativo completo, sueldos, ganadería (hasta el gate de Fase 4) y competir de frente en precisión satelital avanzada.

### Evidencia técnica del cierre de Fase 1 (23/12/2026)

- Build: **0 errores**.
- Unitarios: **2859/2859** estables en 4 corridas completas consecutivas y 15 corridas filtradas de estrés (el validador externo repitió 5 completas y 10 filtradas, todas verdes).
- Integración SQL/RLS: **120/120** (LocalDB descartable con scripts reales de `Script SQL/`).
- JS: **554/554**; `tsc --noEmit` OK; `generate-landing-pricing.cjs --check` OK (5 archivos); `security-static.spec.ts` **6/6**.
- Cobertura unitaria (`TestResults/coverage-final13`): global **81,6% líneas / 69,3% ramas** (deuda legada documentada); 100% en `SuscripcionMercadoPagoService`, `SuscripcionVigenciaService`, `PortalPublicoService`, `MercadoPagoSuscripcionClient`, `PlanLicenciaService`, `SuperAdminPanelService`, `StartupPolicy`, `UpdateAsync` de `LicenciaService` y controllers nuevos. Job de vigencia 95,9% líneas/100% ramas (sólo llaves de cierre del compilador).
- **Migración local ejecutada el 23/12/2026:** `migracion_2026_12.sql`, `fks_compuestas.sql`, `IX_indices.sql`, `sp_labores.sql` y `rls_multitenancy.sql` con `sqlcmd -I` (EXIT=0). Base con 55 tablas, seed de planes (Gratuito 0 / Premium 29.900 / Asesor-Empresa 59.900), `TenantPolicy` con 45 tablas (42 predicados estrictos + 3 opcionales) y 135 predicados BLOCK, grants de `agroform_app_role`/`agroform_system_role`, FKs compuestas e índices OK; datos previos conservados (`Licencias=1`, `Usuarios=0`, `Campos=0`, `Campanias=0`). La única licencia local existente (`Prueba S.A.`) quedó con `IdPlan NULL` porque el backfill sólo aplica a `EsPlanGratuito=1`.

### Evidencia técnica del cierre de deuda técnica de Fase 1 (24/12/2026)

- **Estado:** ítems 1–9 del inventario de deuda implementados, cubiertos por tests y **validados externamente (6.ª pasada, 25/12/2026: APTO sin hallazgos)**: locks SQL multi-instancia (`sp_getapplock`) y update atómico de campaña, importación transaccional/idempotente, preview de importación con advertencia de límites del plan, XLSX robusto (hoja visible/estilos/fechas/fórmulas), KML/GeoJSON con multipolígonos y huecos, margen configurado en comparativa entre campos, flags `PermiteSatelite`/`PermiteIA` con enforcement `403 PLAN_LIMIT` (sin bloquear `/satelite/health`), y PWA offline v2 con edición/eliminación de pendientes y recientes + foto opcional en SQL (`AdjuntoOperacion` con RLS/grants/índices, JPEG ≤300 KB/1280 px, 1 por operación).
- **Verificación:** build **0 errores / 0 advertencias**; unitarios **3167/3167** estables en 3 corridas aisladas consecutivas; integración SQL/RLS descartable **157/157** (2 corridas); JS **646/646**; typecheck OK; landing `--check` OK (5 archivos); `security-static.spec.ts` **6/6**; cobertura coverlet `TestResults/coverage-final6` + `TestResults/coverage-integration6` con cobertura focalizada verificada en la lógica nueva/modificada (100% en la mayoría de servicios/controllers nuevos; ramas relacionales cubiertas por integración; ramas no cubiertas documentadas: lote sin superficie en `CampaniaService`, defensiva `tipo != origen` en `CopiarPropiedadesEditables`, ramas preexistentes de `SateliteController`/`ActividadController` y llaves de cierre del compilador); cobertura global unitaria **82,93% líneas / 71,28% ramas** (deuda legada preexistente).
- **Scripts SQL:** `base_datos.sql`/`migracion_2026_12.sql`/`rls_multitenancy.sql`/`IX_indices.sql` actualizados de forma idempotente y probados en la base descartable de integración (incluida migración de base vieja con backfill de flags de plan y `AdjuntoOperacion` con RLS). **No se ejecutó DDL sobre la base local `AgroForm` ni staging/producción en esta etapa**; queda pendiente aplicar la migración incremental con backup y autorización explícita (`sqlcmd -I`), sin ejecutar `base_datos.sql` sobre bases existentes.
- **Correcciones tras 1.ª validación externa independiente (NO APTO → corregida):** stock de recientes offline preservado en edición, atomicidad/rollback de importación ante excepción/fallo de compensación, edición de `crear` ya sincronizado convertida a `actualizar`, borrado de adjuntos al eliminar operaciones + validación de operación viva, límites de subida/dimensiones JPEG en servidor (≤1280 px), timeout de lock configurable y documentación de cobertura honesta. Verificado: build 0 errores/0 advertencias; unitarios 3152/3152 (3 corridas); integración 145/145; JS 632/632; typecheck/landing/security-static OK. Pendiente: 2.ª pasada del validador externo.
- **Correcciones tras 2.ª validación externa independiente (NO APTO → corregida):** M1 Siembra conserva `IdCicloCultivo` al editarse sin ciclo (backend + fallback frontend con `lote.idCicloActivo`; tests unitarios/integración/JS); B1 error de DB en validación de plan satelital devuelve `503 SERVICE_UNAVAILABLE` en vez de `403 PLAN_LIMIT` (cookie y API key; health intacto). Verificado: build 0 errores/0 advertencias; unitarios 3157/3157 (3 corridas); integración 146/146 (2 corridas); JS 633/633; typecheck/landing/security-static OK. Pendiente: 3.ª pasada del validador externo.
- **Correcciones tras 3.ª validación externa independiente (NO APTO → corregida):** bloqueante/alto de transacciones manuales bajo `EnableRetryOnFailure` resuelto con `EfTransactionHelper` + `ExecutionStrategy` en gastos, labores (alta/edición/borrado), stock y compras (borrado online vuelve a funcionar); validación al crear labor offline responde 400 en vez de 503; UI satelital oculta capas NDVI/NDWI y muestra aviso si el plan no permite (fail-closed); timeout del semáforo de `PlanLicenciaLock`; documentación competitiva y de cobertura ajustadas. Verificado: build 0 errores/0 advertencias; unitarios 3167/3167 (3 corridas aisladas); integración 153/153 (2 corridas, incluye `TransaccionesRetryIntegrationTests`); JS 642/642; typecheck/landing/security-static OK. Pendiente: 4.ª pasada del validador externo.
- **Correcciones tras 4.ª validación externa independiente (NO APTO → corregida):** SW `VERSION_CACHE` v4 (+ bytes de `sw.js`) para invalidar caché de JS viejo con HTML nuevo; reset de `Id` por intento en altas bajo `PlanLicenciaLock` (Campo/Lote/Usuario/Campaña) con tests de commit fallido+reintento (`TransaccionesRetryIntegrationTests` 11/11, sin 544 ni duplicados). Verificado: build 0/0; unitarios 3167/3167 (3 corridas aisladas); integración 157/157 (2 corridas); JS 642/642; typecheck/landing/security-static OK (cobertura final5 82,92% líneas / 71,28% ramas globales). Pendiente: 5.ª pasada del validador externo.
- **Correcciones tras 5.ª validación externa independiente (NO APTO → corregida):** `ImportacionParserGeometriaTests` incorporada a la colección serial `ImportacionServiceSerial` (elimina carrera de estado estático en tests); `CompraProductoService.DeleteAsync` elimina los adjuntos del gasto asociado dentro de la transacción (+ test de integración con adjunto); `reiniciarModoNuevo`/`iniciarEdicionReciente`/`iniciarEdicionItemCola` invalidan compresiones de foto pendientes vía `limpiarFotoFormulario()`/`secuenciaFoto` (+ tests JS con compresión diferida). Verificado: build 0/0; unitarios **3167/3167** (3 corridas aisladas); integración **157/157** (2 corridas); JS **646/646**; typecheck/landing/security-static OK (cobertura `coverage-final6`/`coverage-integration6`, global unitaria 82,93% líneas / 71,28% ramas).
- **Validación externa final (6.ª pasada, 25/12/2026): APTO para cerrar la deuda técnica de Fase 1**, sin hallazgos bloqueantes, altos, medios ni bajos. El validador confirmó los cierres de la 5.ª pasada y ejecutó build, filtro de importación 108/108, test de lock paralelo 5/5, unitarios 3167/3167 ×3, integración 157/157 ×2, JS 646/646, typecheck/landing/security-static y revisión de cobertura/documentación sin regresiones. Deuda técnica de código cerrada y commiteada en `9032539`; pendientes exclusivos del owner/operación: prueba manual en celular real y aplicar SQL incremental con backup/autorización en local/staging/producción (no se ejecutó DDL sobre bases existentes).

---

## 2. Tabla de etapas (hoja de ruta)

| Fase | Ventana | Objetivo | Estado al 24/12/2026 | Gate / qué falta |
|---|---|---|---|---|
| **Fase 0 — Fundaciones y beta cerrada** | 22 dic 2026 – 28 feb 2027 | Poder desplegar, marca RindeCampo, PWA offline, cierre compartible, precio configurable, importación, onboarding/límites | **Cerrada técnicamente / validada externamente (APTO).** 0.3–0.7 hechos; 0.1 código hecho; 0.2 parcial (operación/UAT); 0.8 en curso owner; 0.9 gate pendiente | UAT/secretos P0.1, deploy staging/prod, dominio/INPI/redes, 5–10 design partners, entrevistas y precio validado |
| **Fase 1 — MVP vendible** | Mar–Abr 2027 | Planes + cobro Mercado Pago, stock, granos/ingresos/margen, portal público, SuperAdmin, landing SEO/GEO | **Implementada y validada (6.ª pasada APTO).** Commit `4a9c415`, migración local OK. Pendiente UAT con credenciales MP reales y staging/producción | UAT local/staging, credenciales MP sandbox, confirmación PDF/marca Gratuito, deploy, primeros 10–20 clientes pagando, >70% PDF de cierre |
| **Fase 2 — Lanzamiento comercial 2027/28** | May–Jul 2027 | Salir a pre-siembra con captura WhatsApp/IA, alertas, integraciones, white label y operación comercial | **Planificada (no iniciada)** — plan `plans/plan-fase-2-2026-12-25.md` | Captura WhatsApp/voz/foto+IA, alertas proactivas+push, órdenes de trabajo/contratistas/SENASA, integraciones maquinaria/BCR/ARCA export, white label/cartera/portal productor/roles; gate: 25–50 clientes pagando |
| **Fase 3 — Consolidación agrícola** | Ago–Dic 2027 | Retención, white label completo, benchmark opt-in, integraciones profundas, reportes ejecutivos | **No iniciada** | Benchmark, campaña vs campaña, presupuesto vs real, integraciones profundas, plan anual; gate: 75–150 clientes, margen positivo |
| **Fase 4 — “Agro completo” y gate ganadero** | Ene–Mar 2028 | Cerrar deuda agrícola priorizada y decidir con evidencia si arranca ganadería | **No iniciada** | Checklist agro completo + 10 clientes mixtos + 3–5 design partners ganaderos; si no se cumple, no arranca ganadería |
| **Fase 5 — Expansión ganadera** | 2028 (post-gate) | MVP ganadero: rodeo, potreros, movimientos, sanidad, reproducción, pesajes, economía ganadera | **No iniciada** | Beta con 5–10 clientes mixtos |

### Detalle Fase 0 / Fase 1

| Sub-etapa | Estado |
|---|---|
| 0.1 Identidad/marca/landing/SEO base | Código **hecho**; externo pendiente (dominio, INPI, redes, WhatsApp, Resend) |
| 0.2 Seguridad/operación/API keys/CSP/health | **Parcial:** código hecho; faltan P0.1, staging/prod, backups, UAT |
| 0.3 PWA móvil/offline | **Hecho** (altas offline de 5 tipos + edición/eliminación offline y foto opcional desde el cierre de deuda del 24/12/2026; pendiente prueba manual en dispositivo físico) |
| 0.4 Cierre compartible + marca asesor | **Hecho** |
| 0.5 Precio de grano configurable / margen | **Hecho** (ampliado en Fase 1 con granos.ar, ventas e ingresos/margen real) |
| 0.6 Importación CSV/XLSX/KML/GeoJSON | **Hecho** (XLSX con hoja visible/estilos/fechas/fórmulas y KML/GeoJSON con multipolígonos/huecos desde el cierre de deuda del 24/12/2026) |
| 0.7 Onboarding + límites Plan Gratuito | **Hecho** |
| 0.8 Validación comercial / design partners | **En curso owner** |
| 0.9 Gate Fase 0 | **Pendiente owner** |
| Fase 1 — Olas 1–5 | **Hechas y validadas**; pendiente UAT/owner y deploy |

---

## 3. Qué se implementó en Fase 1 (capacidades ya cubiertas)

- **Ola 1 — Planes y Mercado Pago Suscripciones:** catálogo `PlanLicencia` editable (Gratuito/Premium/Asesor-Empresa, precios semilla ARS 0 / 29.900 / 59.900, prueba de 30 días configurable); límites del Gratuito (1 campo, 200 ha, 10 lotes, 1 usuario, 1 campaña, 1 PDF por campaña; marca parametrizada); enforcement server-side en Campo/Lote/Usuario/Campaña/importación/cierre; cliente `preapproval`/`preapproval_plan`, webhook HMAC idempotente, conciliación SuperAdmin, ciclo de vida con gracia/avisos in-app/email, job de vigencia, bloqueo de doble suscripción y cambio de plan desde licencia con auditoría.
- **Ola 2 — Stock:** depósitos, productos, stock por depósito (negativo permitido), movimientos, compras como gasto de campaña sin doble conteo, consumo desde labores (Siembra/Pulverización/Fertilización) con reversión, UI de consumo en Actividad Rápida y concurrencia con locks SQL validada en integración.
- **Ola 3 — Granos:** ventas por campaña/cultivo/lote, ingresos/margen real en cierre/PDF/Reporte Integral/portal; cliente backend `granos.ar` (pizarra, histórico, dólar, FAS) con caché, fallback desactualizado y atribución; precios configurables y actualización manual sólo Administrador/SuperAdmin.
- **Ola 4 — Portal público y SuperAdmin:** enlace read-only con token 256 bits hasheado SHA-256, expiración/revocación, rate limit, `noindex/no-store/no-referrer`, 404 genérico y PDF sólo en portal de campaña; panel SuperAdmin con KPIs, clientes, riesgo, métricas/CSV, pagos/conciliación, ficha con notas/auditoría y eventos webhook.
- **Ola 5 — Landing/SEO/GEO:** 31 páginas públicas, `pricing.json` como fuente única con generador (`npm run build:landing`/`--check`), `llms.txt`/`llms-full.txt`, sitemap/robots, JSON-LD, canonical/OG/Twitter y calculadora local compatible con CSP.
- **Transversal:** multi-tenancy/RLS, API keys por licencia, CSRF/CSP self-host, auditoría, `version.md` y documentación de cierre.

---

## 4. Matriz competitiva actualizada (RindeCampo al 24/12/2026)

| Capacidad | RindeCampo hoy | Referentes que lo tienen | Estado / prioridad |
|---|---|---|---|
| Labores agrícolas profundas | **Sí** (9 tipos, atributos técnicos, ARS/USD) | SIMA, Albor, Agrobit, Diario de Campo, AgerCampo | Cubierto — base diferencial |
| Costos, ventas, ingresos y margen real | **Sí** (precios configurables + granos.ar, ventas/margen en cierre/PDF/reporte/portal) | Surco, Potrerito, AgroCore, AgroPAI | Cubierto — antes era una brecha |
| Cierre de campaña PDF + marca del asesor + portal read-only | **Sí** | Albor/SIMA lo tienen; pocos lo comunican como beneficio principal | **Cuña comercial** |
| Stock/insumos por depósito, compras, consumo desde labores | **Sí** (stock negativo permitido, historial) | AgerCampo, Ñandú, SIMA, Albor | Cubierto MVP; falta catálogo SENASA/remitos/órdenes |
| PWA móvil/offline | **Sí**: altas/edición/eliminación offline de 5 tipos + foto opcional comprimida (JPEG ≤300 KB/1280 px) con sincronización idempotente y recientes de 7 días; falta push y prueba manual en dispositivo físico | Albor App, SIMA, Auravant, Diario de Campo, FIELD notebook | Cubierto MVP offline; push/nativa sólo si los usuarios la piden |
| Captura por WhatsApp / audio / foto + IA | **No** (solo formularios web/PWA + importación) | Surco, Potrerito, AgerCampo, Ñandú, Diario de Campo, SIMA (SAVIA) | **Brecha crítica Fase 2** — “table stakes” en 2027 |
| Alertas proactivas (heladas, lluvia, ventana de aplicación, recordatorios) | **No** (hay clima/registros y avisos de suscripción, no alertas agronómicas) | Surco, Potrerito, Agrobit iAgro, Auravant | **Brecha Fase 2** |
| Maquinaria/mapas de rinde/ambientes/prescripción | **No** (solo import CSV/KML/GeoJSON y NDVI/índices satelitales básicos) | Auravant, FieldView, GeoAgro, Albor, Diario, Potrerito | **Brecha Fase 2/3** — integrar antes que construir |
| Agricultura de precisión avanzada (ambientes, prescripción variable, plagas/malezas por foto IA) | **No** | Auravant, SIMA, FieldView, AgerCampo, Potrerito | No pelear de frente; integrar / sumar selectivo Fase 2–3 |
| Órdenes de trabajo, contratistas, aplicadores, SENASA, trazabilidad | **No** (hay labores/consumo, no orden de trabajo ni portal contratista) | FIELD notebook, Surco, Potrerito, Auravant | Fase 2/3 selectivo |
| ARCA / facturación / IVA / contabilidad / cuentas corrientes | **No** | Ñandú, AgerCampo, Agrobit, Diario de Campo, AgroCore | Export contable/ARCA selectivo Fase 2; facturación electrónica como add-on; **no ERP contable completo** |
| ERP administrativo (proveedores, bancos, sueldos, presupuesto, cash flow) | **No** / parcial | Albor, SIMA, Agrobit, AgerSoft, Ñandú, AgroCore, AgroPAI | **Fuera de foco directo**; evaluar presupuesto/real, cash flow y reportes ejecutivos en Fase 3 |
| White label completo / multi-asesor / portal productor / roles avanzados | **Parcial**: marca asesor en PDF/portal, portal read-only, roles Admin/Operador/SuperAdmin; sin subdominio, plantillas ni cartera multi-cliente | SIMA Lite, Albor, AgroPAI, estudios/asesorías | Fase 2–3 |
| Benchmark / comunidad / datos | **No** | CREA DAT, Aapresid Conecta | Fase 3 (opt-in y anónimo) |
| Bimonetario, precios de mercado, pizarra | **Sí/parcial**: ARS/USD, dólar oficial, granos.ar (pizarra, histórico, dólar, FAS); sin BCR/Cañuelas/Liniers/futuros | Surco, Potrerito, AgroCore, AgroPAI | Ampliar integraciones Fase 2–3 |
| Ganadería | **No** | Diario de Campo, Ñandú, Potrerito, Albor, Agrobit, Tambero, GanaderiAPP, Vacuno, MiCampoDigital, ProCampo.ar | **Fase 4 gate / Fase 5 MVP acotado** |
| Landing, SEO/GEO, precios públicos, calculadora, `llms.txt` | **Sí** (31 páginas, fuente única de precios, generador `--check`) | Surco, Potrerito, Auravant tienen presencia; muchos incumbent “a consultar” | Hecho; falta dominio real, GSC/Bing, analítica, casos y contenidos de campaña |
| Multi-tenant/RLS, API keys por licencia, seguridad, auditoría | **Sí** | Pocos lo declaran públicamente | Ventaja estructural |
| Operación vendible (deploy, backups, UAT, monitoreo, secretos) | **Parcial** | — | **Bloqueante de salida:** P0.1, staging/prod, UAT, monitoreo |

### Lectura competitiva resumida

- Casi nadie es fuerte **al mismo tiempo** en captura simple, profundidad de labores/costos y cierre de campaña económico compartible.
- Los grandes (Albor, SIMA, Agrobit, AgerSoft, Diario de Campo) tienen amplitud y distribución, pero son pesados, caros o “a consultar”.
- Los nuevos (Surco, Potrerito, AgroPAI, Ñandú) capturan con WhatsApp/IA y precio bajo, pero tienen menor profundidad en cierre formal/gestión económica.
- **RindeCampo ya cubre la cuña**: labores simples + costos/ingresos/margen real + cierre PDF con marca + portal + stock + planes/cobro + landing/SEO. La brecha principal pasó de “no tener producto” a **captura/automatización, integraciones, white label y operación/validación comercial**.

---

## 5. Brechas priorizadas

### 5.1 Bloqueantes operativos/comerciales (no son features)

1. **P0.1:** rotación/purga de secretos históricos y key ring.
2. **Deploy staging/producción:** HTTPS, backups probados, monitoreo y runbook.
3. **Mercado Pago:** credenciales reales (`AccessToken`/`WebhookSecret`/`UseSandbox`) y URL de webhook en el panel MP; validación sandbox de suscripción/renovación/cancelación.
4. **UAT:** alta, onboarding, carga offline, stock, venta de grano, cierre PDF, portal y SuperAdmin en local/staging.
5. **Marca y presencia:** `rindecampo.com.ar`/`.com`/`.lat` en NIC.ar, INPI (clases 9, 42, 35), redes, email verificado (Resend), WhatsApp comercial, Google Search Console/Bing/analítica.
6. **Validación comercial:** 15–20 entrevistas, 5–10 design partners, hipótesis de precio validadas, primeros 10–20 clientes pagando y >70% de activos generando PDF de cierre.
7. **Confirmación de producto:** si el Plan Gratuito mantiene 1 PDF por campaña y bloqueo de marca del asesor; revisión editorial de precios/landing.

### 5.2 Fase 2 — lo que más falta contra la competencia

**Plan operativo y paridad competitiva (25/12/2026):** `plans/plan-fase-2-2026-12-25.md` — olas 0–7, checklist must-have para lanzar y decisiones a confirmar con el owner. Las brechas de abajo son el punto de partida; el plan agrega órdenes de trabajo/contratistas/SENASA, mercados ampliados, export contable/ARCA y push/notificaciones dentro de la paridad mínima.

1. **Captura por WhatsApp / voz / foto con IA** y confirmación del usuario (mayor ausencia frente a Surco, Potrerito, AgerCampo, Ñandú, Diario de Campo y SIMA/SAVIA).
2. **Alertas proactivas:** heladas, lluvia, ventana de aplicación, recordatorios y vencimientos por email/push/WhatsApp.
3. **Integraciones selectivas:** John Deere Operations Center / FieldView (mapas de siembra/cosecha/aplicación), BCR/Cañuelas si se amplía precios, exportación contable/ARCA (CSV/PDF o add-on).
4. **PWA más completa:** push/notificaciones y prueba manual en dispositivo real; evaluar wrapper/nativa sólo si se pide (edición/eliminación offline y foto opcional ya cerradas el 24/12/2026).
5. **White label/asesor:** marca, plantillas, cartera multi-cliente, portal del productor y roles avanzados.
6. **Órdenes de trabajo / aplicadores / contratistas / SENASA** y lectura IA de remitos/análisis (selectivo).

### 5.3 Fase 3 — consolidación

- Benchmark anónimo opt-in, campaña vs campaña, presupuesto vs real, reportes ejecutivos, cash flow, plan anual/expansión, integraciones más profundas, observabilidad/E2E y performance.

### 5.4 Fase 4–5 — expansión

- Ganadería sólo después del gate con evidencia: 10 clientes mixtos + 3–5 design partners ganaderos; si no se cumple, seguir profundizando agrícola y revisar el gate cada trimestre.

### 5.5 Lo que deliberadamente NO conviene perseguir de frente

- ERP contable completo, sueldos, facturación/IVA completo, feedlot/tambo, trazabilidad blockchain y prescripción/precisión avanzada propia. La estrategia es cerrar el hueco de **cierre de campaña + labores simples + stock + margen real + portal** e **integrar** maquinaria, ARCA, WhatsApp/IA y precisión con partners.

---

## 6. Próximos pasos concretos

1. Probar la app local (`dotnet run --project AgroForm.Web`, `https://localhost:7001`) con la base `AgroForm` ya migrada; asignar plan a la licencia local o registrar una cuenta nueva.
2. Configurar credenciales sandbox de Mercado Pago y completar UAT de planes/checkout/webhook/cancelación.
3. Preparar staging con backup, ejecutar scripts con `sqlcmd -I` (o SSMS con `QUOTED_IDENTIFIER ON`) y smoke de `/health`, login, aislamiento y CSP.
4. Cerrar acción del owner: P0.1/secretos, dominio/INPI/redes, email verificado, GSC/Bing/analítica.
5. Arrancar validación comercial (entrevistas/design partners) mientras se define el alcance fino de Fase 2 (WhatsApp/IA, alertas, integraciones, white label).
6. Recién después planificar Fase 3/4 según métricas de uso, conversión y margen por tenant.
7. **Plan de cierre de deuda técnica Fase 1:** `plans/plan-cierre-deuda-fase-1-2026-12-24.md` — **ejecutado el 24/12/2026** (locks SQL, atomicidad campaña/importación, preview límites, XLSX/KML/GeoJSON, margen comparativa, flags satélite/IA, PWA offline edición/eliminación + foto); deuda de código cerrada y commiteada en `9032539`; pendientes: prueba manual en dispositivo, validación externa final (6.ª pasada APTO) y DDL autorizado en local/staging/producción. Detalle y verificación en `version.md`.
8. **Fase 2:** cerrar las decisiones del plan (`plans/plan-fase-2-2026-12-25.md`, sección 3), ejecutar la Ola 0 (precondiciones de lanzamiento) y arrancar Ola 1 (WhatsApp/voz/foto+IA) + Ola 3 (alertas/push) + Ola 6 (white label/cartera/portal/roles) según capacidad; no lanzar sin el checklist de paridad mínima.

---

## 7. Referencias

- `docs/producto/hoja-de-ruta.md` — fases, ventanas y gates.
- `docs/producto/analisis-competitivo-y-estrategia.md` — mapa competitivo, precios de referencia, FODA (relevamiento 21/12/2026).
- `docs/producto/implementacion-fase-1-2026-12-23.md` — detalle de Olas 1–5, validaciones y verificación.
- `docs/producto/implementacion-fase-0-2026-12-22.md`, `docs/producto/implementacion-0.7-onboarding-limites-2026-12-22.md`, `docs/producto/implementacion-0.4-cierre-compartido-2026-12-22.md`, `docs/producto/implementacion-0.3-pwa-offline-2026-12-22.md` — detalle Fase 0.
- `plans/plan-fase-0-2026-12.md`, `plans/plan-fase-1-2026-12-23.md` — planes operativos.
- `version.md` — historial de cambios y verificaciones.
