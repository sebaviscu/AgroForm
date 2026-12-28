# Hoja de ruta — RindeCampo

- **Fecha:** 21 de diciembre de 2026
- **Producto:** `AgroForm` en el repositorio; nombre comercial **RindeCampo**.
- **Contexto:** ver `docs/producto/analisis-competitivo-y-estrategia.md` para mercado, competencia, FODA, naming, SEO/GEO y pricing.
- **Alcance de esta hoja:** llevar el producto agrícola de "candidato no desplegable" a SaaS vendible y estable; recién después iniciar la expansión ganadera.
- **Supuesto de capacidad:** equipo chico (1–2 desarrolladores + fundador). Las fechas y esfuerzos son indicativos y deben ajustarse al ritmo real.

---

## Estado de avance

> **Foto al 24/12/2026:** estado del producto, tabla de fases, matriz competitiva actualizada y brechas priorizadas en `docs/producto/estado-y-brechas-2026-12-24.md`. Resumen: Fase 0 cerrada técnicamente (pendientes operativos/comerciales del owner), Fase 1 implementada/validada externamente y migrada en local (commit `4a9c415`), Fase 2 aún no iniciada.
> **Plan Fase 2 (25/12/2026):** creado `plans/plan-fase-2-2026-12-25.md` como fuente operativa de la Fase 2 con **principio de paridad competitiva**: antes de lanzar hay que cubrir al menos lo que ya ofrecen Surco, Potrerito, AgerCampo, Ñandú, SIMA Lite/Albor, FIELD notebook y Diario de Campo en captura WhatsApp/voz/foto+IA, alertas proactivas y push, órdenes de trabajo/contratistas/SENASA, export contable/ARCA y mercados ampliados, integraciones de maquinaria con fallback e white label/cartera/portal del productor/roles. Incluye Olas 0–7, checklist must-have y decisiones a confirmar con el owner; Fase 2 sigue no iniciada.
> **Implementación incremental Fase 2 (26/12/2026):** implementadas las Olas 1–5 y Ola 6 parcial (WhatsApp/voz/foto+IA con confirmación, asistente/lectura de documentos, alertas + Web Push + WhatsApp con vínculo verificado, órdenes de trabajo/token/SENASA/remitos, export contable CSV y mapas CSV, white label colores/texto y cartera `ClienteAsesor`); revisión `agroform-reviewer` con correcciones de seguridad (SSRF push, idempotencia, cupos, `IA:Habilitado`, CSV formula injection, etc.). Detalle, verificación y pendientes P0 (Ola 0, portal productor/roles/branding visual, XLSX/PDF, integraciones API, validación externa) en `docs/producto/implementacion-fase-2-2026-12-26.md`. **Plan de cierre de pendientes:** `plans/plan-cierre-fase-2-pendientes-2026-12-26.md` (Olas A–H).
> **Cierre de desarrollo Fase 2 (28/12/2026):** completados **B5** (marca por cliente de la cartera con precedencia cliente→licencia→RindeCampo, `MarcaClienteAsesor` + RLS/grants, resolución server-side por exclusividad de campaña/campo, UI en `/ClienteAsesor/Index`), **B6** (branding de emails transaccionales de alertas/suscripción con nombre/pie/logo del asesor dentro del dominio verificado `From` y `vía RindeCampo`, fallback RindeCampo, sin cambios de esquema) y **F5** (órdenes de trabajo completas: múltiples productos con labores/movimientos separados y rollback transaccional, PDF con marca/SENASA/croquis-mapa, adjuntos binarios `AdjuntosOrdenTrabajo` con tipos/límites/magic bytes/RLS, UI/JS y tests). SQL/RLS queda en **65 FILTER / 195 BLOCK**. Verificación: build 0 errores, unitarios 4300/4300, integración SQL/RLS 216/216, JS 844/844, typecheck/landing/security-static OK (revisión independiente final con hallazgos corregidos y segunda ronda sin críticos/altos/medios). El código de Fase 2 queda cerrado en su alcance; sólo restan pendientes externos/owner: Ola 0, D3 (sandbox/dispositivo), F2/F3 (APIs maquinaria/mercados con partner/fuente licenciada), F4 (add-on ARCA no aprobado; export contable cubierto), F6 (PWA/push en dispositivos reales), UAT y validación externa independiente hasta APTO. Detalle en `docs/producto/implementacion-fase-2-2026-12-26.md` y `version.md`.
> **Cierre de pendientes Fase 2 (27/12/2026):** completados B1 branding visual (PDF/portal/reporte), B2 roles `Productor`/`Lectura`/`Contador` + matriz `PermisosRol`, B3 alcance por `ClienteAsesor` (claim + filtros + bloqueo global fail-closed en endpoints no habilitados), B4 portal autenticado del productor (`/Portal/MiPortal`), C1/C3 export XLSX/PDF + conciliación, C2 auditoría persistente (`AuditoriasExportacion`), D1 webhook WhatsApp asíncrono con cola persistente (`MensajesWebhookWhatsApp` + job), D2 tokens/costos IA y presupuesto global, F1 importación Shapefile/ISOXML/XML (además de CSV), correcciones de la revisión independiente (consumo IA, scopes de cola, FKs de auditoría, alcance en lote) y documentación ADR 0003/0004 + runbook/checklist de operación. SQL/RLS actualizado a **63 FILTER / 189 BLOCK**. Queda pendiente: re-revisión/validación externa APTO, Ola 0 owner, prueba real sandbox/dispositivo, branding por cliente/emails (diferidos), APIs de maquinaria/mercados con partner, cobertura final y UAT/release. Detalle en `docs/producto/implementacion-fase-2-2026-12-26.md`.
> **Cierre de deuda técnica Fase 1 (24/12/2026):** ejecutado el plan `plans/plan-cierre-deuda-fase-1-2026-12-24.md` (locks SQL `sp_getapplock` y atomicidad de campaña/importación, preview de importación con aviso de límites del plan, XLSX/KML/GeoJSON robustos, margen en comparativa, flags satélite/IA con bloqueo por plan, PWA offline v2 con edición/eliminación y foto opcional en SQL con RLS). Corregidos los hallazgos de las 5 primeras validaciones externas (incluyendo transacciones con `EnableRetryOnFailure`, stock/ciclo en offline, adjuntos huérfanos, UI satelital por plan, timeout de semáforo, SW cache v4, reseteo de Id en altas con reintento, colección serial de tests de importación, adjuntos de compras y compresión de foto tardía). Verificación: build 0 errores/0 advertencias; unitarios **3167/3167** estables en 3 corridas aisladas; integración SQL/RLS **157/157** (2 corridas); JS **646/646**; typecheck/landing/security-static OK; cobertura focalizada verificada (`TestResults/coverage-final6`/`coverage-integration6`; global unitaria 82,93% líneas / 71,28% ramas; ramas no cubiertas documentadas); detalle en `version.md`. **6.ª validación externa independiente (25/12/2026): APTO para cerrar la deuda técnica de Fase 1, sin hallazgos.** Deuda de código cerrada y commiteada en `9032539`. Pendientes del owner: prueba manual en celular real y aplicar SQL incremental con backup/autorización en local/staging/producción (no se ejecutó DDL sobre bases existentes).
> **Cierre técnico de olas (22/12/2026):** 0.1, 0.3, 0.4, 0.5, 0.6 y 0.7 implementadas, revisadas, verificadas y commiteadas; 0.2 con código completo (API keys, grants, health, CSP/self-host) y pendientes operativos/UAT del owner; 0.8 y 0.9 pendientes del owner/ambiente. Ver `plans/plan-fase-0-2026-12.md` sección 16.
> **Plan Fase 1 (23/12/2026):** alcance acordado en `plans/plan-fase-1-2026-12-23.md` (planes + Mercado Pago Suscripciones, stock/insumos por depósito, ventas de granos + granos.ar, portal público con hash, SuperAdmin y landing SEO/GEO). **Implementación, correcciones y validación externa (23/12/2026):** Olas 1-5 implementadas; corregidos los hallazgos de las cinco validaciones externas independientes (transacción anidada offline, vigencia/avisos de suscripciones, UI consumo stock, concurrencia con locks, Reporte Integral, portal por campo/consumos netos, landing/llms y precios fuente única, forzar solo admin, plan capabilities/trial, cobertura y bajos; segunda pasada de mapeo real de pagos MP, allowlist `/Plan`, consumos de portal, fechas de respaldo/gracia, doble checkout, plan en edición de licencia y job de vigencia; tercera pasada de múltiples suscripciones/pending, `pending` nunca pagada cancelada/expirada sin período gratis, conciliación por `MpPaymentId` con `/v1/payments` + fallback, reintentos de pago rechazado/aprobado sin recalcular gracia ni retroceder período, y cobertura de `LicenciaService.UpdateAsync`; cuarta pasada de aplicación monotónica de pagos aprobados fuera de orden, reutilización de la clasificación de vigencia para otras suscripciones y test de expirada reforzado; quinta pasada de determinismo de tests: Mapster configurado una sola vez por module initializer y sin reconfiguraciones globales concurrentes). **Sexta pasada del validador externo independiente: APTO PARA CERRAR** (sin bloqueantes/altos/medios; único bajo cosmético de orden documental corregido). Verificación: build 0 errores, unitarios 2859/2859 estables en 4 corridas completas y 15 filtradas de estrés (validador: 5 completas y 10 filtradas), integración SQL/RLS 120/120, JS 554/554, typecheck, build:landing y security-static 6/6; cobertura final `TestResults/coverage-final13`; ver `docs/producto/implementacion-fase-1-2026-12-23.md`. **Migración local aplicada (23/12/2026):** base `AgroForm` en `.\SQLEXPRESS` migrada con backup previo (`AgroForm_pre_fase1_20261223.bak`), scripts `migracion_2026_12.sql`, `fks_compuestas.sql`, `IX_indices.sql`, `sp_labores.sql` y `rls_multitenancy.sql` con `sqlcmd -I` (EXIT=0, 55 tablas, planes seed, RLS/grants y FKs verificados). Pendientes owner/operación (credenciales MP, confirmación PDF/marca Gratuito, migración SQL en staging/producción con backup/autorización, UAT y pendientes externos Fase 0).

- **2026-12-21 — Fase 0 iniciada (incremento 1: identidad y presencia base)**
  - **Hecho:** marca **RindeCampo** unificada en UI, login, registro, layout, menú, PDFs, emails, manifest, `appsettings`, tests, landing y documentación viva. Landing inicial reescrita con la propuesta "Que tu campo rinda cuentas", planes tentativos (beta gratuita / Pro y Asesor próximamente), FAQ, datos estructurados (`schema.org`), `robots.txt`, `sitemap.xml` y `llms.txt`. `plans/landing-page-plan.md` marcado como superseded.
  - **Pendiente externo:** verificar/registrar `rindecampo.com.ar` (NIC.ar), marca en INPI (clases 9, 42, 35) y handles de redes; definir WhatsApp comercial y dominio verificado para Resend.
  - **Pendiente técnico de Fase 0:** P0.1/UAT/secretos, PWA móvil/offline, PDF de cierre compartible con marca del asesor, precio de grano configurable, importación Excel/KML, onboarding y entrevistas/design partners.
- **2026-12-22 — Plan detallado de Fase 0**
  - Se creó `plans/plan-fase-0-2026-12.md`: desglose de Fase 0 en sub-etapas 0.1 a 0.9 con estado, responsable, esfuerzo indicativo, checklist, criterios de aceptación, orden de ejecución en rieles paralelos, próximos 5 pasos y dependencias externas. Es el documento operativo para seguir los pendientes día a día; esta hoja de ruta conserva la visión de fases y gates.
- **2026-12-22 — Sub-etapa 0.7 implementada, revisada y verificada (Ola 4: onboarding + límites Plan Gratuito)**
  - `EsPlanGratuito` en `Licencia` (registro público `true`, `[NonUpdatable]`), `PlanLicenciaService`/`PlanLicenciaLock` con límites 1 campo / 200 ha o 10 lotes / 1 usuario / 1 PDF por campaña; enforcement en Campo/Lote/Usuario/Campania (lotes anidados, superficies `<= 0`, referencias, concurrencia), Importación y PDF de cierre; `NestedEntitySanitizer`/limpieza de navegaciones evita grafos que creen campos/lotes extra; UI de Campo/Campaña muestra mensajes `PLAN_LIMIT`.
  - Onboarding de 5 pasos en Home (`_Onboarding.cshtml` + `onboarding.css`) con progreso, enlaces, estado completado y bloque del Plan Gratuito (límites/uso, 1 PDF/campaña, CTA upgrade); `HomeIndexVM.Onboarding` nullable; `OnboardingService` cubre las 9 tablas de labor.
  - Implementado con subagentes backend/frontend disjuntos y revisado en 2 pasadas + residuales por `agroform-reviewer` (3 altos, 4 medios, 4 bajos, 1 alto residual de navegación `Lote.Campo` y 2 bajos corregidos).
  - **Verificación:** build 0 errores/0 advertencias; unitarios **2071/2071**; integración **99/99**; JS **397/397**; typecheck y `security-static` 6/6; cobertura 100% del código nuevo/modificado. Detalle en `docs/producto/implementacion-0.7-onboarding-limites-2026-12-22.md`.
  - **Validación externa (3 pasadas):** 1.ª pasada 2 altos + medios/bajos corregidos; 2.ª pasada detectó 1 alto residual (aislamiento offline entre cuentas), 1 medio (navegación PWA) y 2 bajos, todos corregidos con cookie de identidad offline, limpieza en `layout.js`/`offline.js` fail-closed, `start_url=/Home/Index` + enlace Volver al panel y hardening de marca; 3.ª pasada (commit `e117a87`) **apto para cerrar** sin bloqueantes. Ver `docs/producto/validacion-externa-fase-0-2026-12-22.md`. Verificación final: unitarios **2162/2162**, integración **100/100**, JS **435/435**, build 0 errores, cobertura 100% del código nuevo/modificado.
  - **Pendientes/deuda:** lock de límites por proceso (multi-instancia requiere SQL); carrera residual en `CampaniaController.Update`; sin flujo de pago/upgrade (Fase 1); satélite/IA sin flag de plan; preview de importación no advierte límites; sin DDL/deploy.
- **2026-12-22 — Sub-etapa 0.3 implementada, revisada y verificada (Ola 3: PWA móvil/offline)**
  - Página `/Offline/Index` standalone mobile-first con cola IndexedDB/localStorage, 5 tipos de operación, unidades con nombre/sigla, GPS opcional, sincronización idempotente contra `/Actividad/CrearLabor` y `/Gasto/Create`, `csrfToken` en memoria, vínculo de campaña, cookie de identidad offline + limpieza en logout/cambio de identidad (`layout.js`/`offline.js` fail-closed; `Clear-Site-Data` solo en logout) y Service Worker real con precache/fallback (navegaciones offline al shell `/Offline/Index`).
  - Backend: `OperacionIdempotente` + índice único `(IdLicencia, Tipo, ClaveIdempotencia)`, transacción atómica con reclamo previo de clave, `/Offline/Datos`, validación de campaña activa/lote/ciclo/unidades, `Clear-Site-Data` en logout y cookie `rindecampo_offline_identity` fijada en login/`Offline/Index`/`Offline/Datos`.
  - Implementado con subagentes backend/frontend disjuntos; revisado en 2 pasadas por `agroform-reviewer` (3 altos, 3 medios y 3 bajos corregidos); integración de menú y `geolocation=(self)` por el orquestador.
  - **Verificación:** build 0 errores; unitarios backend 1861/1861 (luego suite completa 1867/1868 con 1 fallo ajeno en `SateliteControllerSecurityTests` por cambios concurrentes de API keys); integración 86/86; JS 375/375; typecheck/security-static 6/6; cobertura 100% del código nuevo/modificado. Detalle en `docs/producto/implementacion-0.3-pwa-offline-2026-12-22.md`.
  - **Pendientes/deuda:** foto opcional diferida; prueba manual en celular real; offline solo altas de 5 tipos (sin edición/eliminación offline); sin DDL/deploy.
- **2026-12-22 — Sub-etapa 0.4 implementada, revisada y verificada (Ola 2: cierre compartible + marca del asesor)**
  - Link público de solo lectura (resumen + PDF) con token 256 bits hasheado SHA-256, expiración configurable (default 30 días), revocación, `noindex`/`no-store`, rate limit y 404 genérico; marca del asesor por licencia (nombre/contacto/logo opcional validado por magic bytes, máx. 512 KB) configurable por Administrador y aplicada al PDF de cierre y al resumen público.
  - Implementado con subagentes backend/frontend en paralelo (archivos disjuntos), integración del menú (`/MarcaAsesor/Index`) y revisión con `agroform-reviewer` (0 bloqueantes, 5 observaciones bajas corregidas: sin fallback a `Host`, `Listar` solo Admin, botón Compartir solo en Finalizada, endpoints anónimos no redirigidos para SuperAdmin sin licencia, `ReporteCompartido:ExpiracionDias` en plantilla, tests de rate limit/migración/rol).
  - **Verificación final:** build 0 errores; unitarios **1655/1655**; integración **68/68**; JS **248/248**; typecheck/list/security-static OK; cobertura 100% del código nuevo/modificado. Detalle en `docs/producto/implementacion-0.4-cierre-compartido-2026-12-22.md`.
  - **Pendientes/deuda:** validación con design partners (0.8); sin DDL/deploy/commit en esta entrada (el commit lo hace el orquestador).
- **2026-12-22 — Sub-etapas 0.5 y 0.6 implementadas, revisadas y verificadas**
  - **0.5 Precio de grano configurable y margen real:** entidad `PrecioGrano` con SQL/RLS/migración, service/controller, pantalla nueva y enlace en menú; `ReportService` sin precios hardcodeados (margen con precios por campaña/cultivo; `MargenDisponible=false` y aviso si falta precio); tests unitarios/integración/JS y cobertura 100% del código nuevo/modificado.
  - **0.6 Importación de campos y lotes:** CSV/TSV/XLSX y KML/GeoJSON con vista previa/confirmación, límites de seguridad, centroide, atomicidad/compensación, serialización de concurrencia y pantalla nueva con enlace en menú; tests unitarios/integración/JS y cobertura 100% del código nuevo/modificado.
  - Implementado con dos subagentes backend (archivos disjuntos) y revisado por `agroform-reviewer`; se corrigieron 2 hallazgos altos, 3 medios y 3 bajos antes de la verificación final.
  - **Verificación final:** build 0 errores/0 advertencias; unitarios 1488/1488; integración 61/61; JS 154/154; typecheck/list OK; `security-static.spec.ts` 6/6; cobertura 100% en el código nuevo/modificado (corrida final focalizada: 157 tests, 100% líneas/ramas).
  - **Pendiente/deuda:** comparativa de campos con margen configurado; idempotencia multi-instancia de importación (índice único SQL); XLSX primera hoja sin fórmulas; KML/GeoJSON solo polígonos simples; no se ejecutó DDL, deploy ni commit. Detalle en `docs/producto/implementacion-fase-0-2026-12-22.md` y `plans/plan-fase-0-2026-12.md`.
- **2026-12-25 — Plan operativo de Fase 2 (paridad competitiva para el lanzamiento 2027/28)**
  - Se creó `plans/plan-fase-2-2026-12-25.md`: matriz de paridad contra la competencia, checklist must-have para lanzar, decisiones a confirmar con el owner y olas 0–7 (0 precondiciones de lanzamiento; 1 captura WhatsApp/voz/foto+IA con confirmación; 2 asistente IA acotado y lectura de documentos; 3 alertas proactivas + Web Push; 4 órdenes de trabajo/contratistas/SENASA/remitos; 5 maquinaria/mapas con fallback, mercados y export contable/ARCA; 6 white label/cartera/portal productor/roles; 7 seguridad, SQL/RLS, UAT, release y GTM).
  - Se actualizaron `docs/producto/estado-y-brechas-2026-12-24.md` (Fase 2 planificada, enlace al plan, corrección de conteo RLS y estado de commit), `docs/producto/analisis-competitivo-y-estrategia.md` (enlace al plan de paridad) y `version.md`.
  - **Verificación:** cambio exclusivamente documental; no se ejecutaron build ni tests (no aplica a cambios de código). Sin commit.

---

## 0. Principios de ejecución

1. **Un solo foco:** cierre de campaña + labores simples para asesores y productores chicos/medianos. No competir de frente con Auravant/FieldView en precisión ni con Albor/SIMA en ERP grande.
2. **Primero lo que bloquea la venta:** seguridad/UAT, marca, móvil/offline, PDF compartible y precios. Después features "lindas".
3. **Integrar antes que construir:** WhatsApp, IA, mapas de maquinaria, ARCA, pagos y clima se integran con proveedores; no se desarrollan desde cero si existe una API razonable.
4. **Cada fase tiene un gate:** no se avanza a la siguiente sin cumplir el criterio de salida y las métricas mínimas.
5. **Ganadería no arranca antes de tiempo:** hay un gate explícito en la Fase 4.
6. **Medir siempre:** activación, uso del cierre de campaña, conversión free→pago, churn, margen bruto por tenant y soporte.
7. **Cambio mínimo y seguro:** toda entidad nueva cumple multi-tenancy (contrato `ITenantEntity`/`IOptionalTenantEntity`), tests de servicios y de seguridad; no se usa `IgnoreQueryFilters`.

---

## 1. Estado de partida (diciembre 2026)

### 1.1 Bloqueantes inmediatos

- **No desplegable:** `version.md` indica candidato 1.0.0-multitenancy; falta UAT y **rotación/purga de secretos históricos y key ring** (P0.1 de `docs/seguridad/auditoria-2026-12.md`). Sin esto no hay beta pública ni pagos.
- **Marca:** unificada a **RindeCampo** en código/UI/PDF/mails/manifest/landing (21/12/2026). Falta verificación y registro formal en NIC.ar/INPI/redes y configurar el dominio/email definitivos.
- **Producto mínimo faltante:** PWA móvil/offline para cargar labores, PDF de cierre compartible con marca, precio de grano configurable (hoy hay precio fijo hardcodeado para el margen), importación de campos/lotes desde Excel/KML, pricing y onboarding. La landing inicial y la base SEO (`llms.txt`, `robots.txt`, `sitemap.xml`) ya están creadas.
- **Documento desactualizado:** `plans/landing-page-plan.md` quedó marcado como superseded el 21/12/2026.

### 1.2 Calendario agrícola argentino (referencia para planificar)

- **Dic 2026 – Ene 2027:** cosecha fina (trigo/cebada) → gancho para cerrar campaña fina con design partners.
- **Campaña gruesa 2026/27:** ya sembrada; cosecha mar–jun 2027 → oportunidad de probar el cierre de campaña con datos reales.
- **Abr–Jul 2027:** pre-siembra de la campaña 2027/28 (fina y planificación de gruesa) → **ventana principal de lanzamiento comercial**.
- **Sep–Nov 2027:** siembra gruesa 2027/28.
- **Dic 2027 – Jun 2028:** cosecha y cierres de campaña 2027/28 → primera temporada completa de cobro/retención.

---

## 2. Resumen de fases

| Fase | Ventana | Objetivo | Gate de salida |
|---|---|---|---|
| **Fase 0 — Fundaciones y beta cerrada** | 22 dic 2026 – 28 feb 2027 | Poder desplegar, tener marca RindeCampo, MVP de captura móvil y cierre compartible, 5–10 design partners | UAT/secretos cerrados; marca verificada; 5 design partners usándolo con datos reales; precio validado con entrevistas |
| **Fase 1 — MVP vendible** | Mar – Abr 2027 | Producto mínimo para vender y cobrar; onboarding simple; cierre de campaña fina/gruesa funcionando; landing y SEO inicial | 10–20 clientes pagando (beta fundador); PDF de cierre usado por >70% de activos; costo por tenant medido |
| **Fase 2 — Lanzamiento comercial 2027/28** | May – Jul 2027 | Salir al mercado en pre-siembra con planes Gratis/Pro/Asesor, captura WhatsApp/IA, stock y pagos; contenido y SEO/GEO | 25–50 clientes pagando; conversión free→paid medida; canal asesor activo; operación de soporte aceitada |
| **Fase 3 — Consolidación agrícola** | Ago – Dic 2027 | Retención, white label asesor, integraciones (maquinaria, ARCA/contador), benchmark y escala comercial | 75–150 clientes pagando; churn anual bajo; margen bruto positivo por tenant; cierre de campaña 2027/28 como rutina |
| **Fase 4 — "Agro completo" y gate ganadero** | Ene – Mar 2028 (revisión) | Cerrar deuda agrícola priorizada y decidir inicio de ganadería con evidencia | Criterios de gate ganadero cumplidos; discovery ganadero con 3–5 design partners |
| **Fase 5 — Expansión ganadera** | 2028 (según gate) | MVP ganadero (rodeo, potreros, movimientos, sanidad, reproducción, pesajes) sobre la base existente | Beta ganadera con 5–10 clientes mixtos; producto agrícola estable y sin regresión |

---

## 3. Fase 0 — Fundaciones y beta cerrada (22 dic 2026 – 28 feb 2027)

**Plan detallado por sub-etapas:** `plans/plan-fase-0-2026-12.md` (sub-etapas 0.1–0.9, checklists, responsables, dependencias y próximos pasos). Este documento conserva la visión de fases y gates; el plan es la fuente operativa para el día a día.

### Objetivo

Pasar de "suite verde en el repo" a "producto desplegable usable por design partners", con marca única y precio validado. **No vender todavía a escala.**

### Entregables

**Seguridad y operación**
- Cerrar P0 pendientes de la auditoría: rotación/purga de secretos históricos y key ring, UAT, backups/restore probados, monitoreo mínimo y runbook de despliegue.
- Ambiente de staging/producción con HTTPS, logs, alertas y backups automáticos.
- Go-live checklist completado (`docs/produccion/`).

**Marca y presencia**
- Verificar `rindecampo.com.ar/.com/.lat` en NIC.ar, INPI (clases 9, 42, 35) y handles de redes. Registrar dominio/marca.
- Reemplazar AgroLab/AgroForm por **RindeCampo** en UI, login, registro, PDFs, mails, manifest, `appsettings`, textos legales y metadatos.
- Landing single-page inicial (no tiene que ser perfecta): propuesta "Que tu campo rinda cuentas", 3 beneficios, capturas, planes tentativos (sin cobro automático aún), formulario de lista de espera/demo, WhatsApp de contacto.
- `llms.txt` y página `/ia` básicas; Google Search Console/Bing configurados.

**Producto mínimo (MVP de beta)**
- PWA móvil/offline: cargar lotes y labores (al menos siembra, pulverización, fertilización, cosecha, gastos) desde el celular con pocos toques, GPS y foto opcional; sincronización al volver la señal.
- PDF de cierre de campaña **compartible** (link/archivo) y con **marca configurable del asesor** (logo/nombre).
- Precio de grano configurable por campaña/cultivo (o carga manual de precio/ingreso) para que el margen/rentabilidad dejen de usar el valor fijo hardcodeado.
- Importación de campos/lotes desde Excel/CSV y KML/GeoJSON (aunque sea asistida).
- Alta self-service de cuenta + campo + campaña con límites de plan Gratis (ver sección 5).
- Onboarding guiado dentro de la app (checklist: crear campo → lotes → campaña → cargar primera labor → generar PDF).

**Validación comercial**
- 15–20 entrevistas con asesores independientes, productores 100–1.000 ha y 2–3 contratistas (guion en sección 9).
- Landing fake-door con planes Gratis / Pro / Asesor para medir interés y solicitudes.
- 5–10 design partners (precio fundador o gratis a cambio de feedback/caso) usando datos reales del cierre de campaña fina 2026/27.
- Definición de precios finales y política de uso razonable; costos variables estimados por tenant.

### Criterio de salida (gate)

- [ ] Deploy estable en producción con backups y monitoreo.
- [ ] UAT y rotación de secretos cerrados; auditoría sin P0 abiertos de código.
- [ ] Marca RindeCampo unificada en todo lo visible; dominio y marca registrados/iniciados.
- [ ] 5 design partners cargando labores reales y al menos 3 PDFs de cierre generados y compartidos.
- [ ] Al menos 10 entrevistas documentadas y 3 hipótesis de precio validadas (disposición a pagar).
- [ ] Tiempo de carga de una labor desde el celular < 60 segundos (medido con usuarios).

### Métricas

- Design partners activos / semana.
- Labores cargadas por campo/semana.
- PDFs de cierre generados.
- Solicitudes de demo/lista de espera.

---

## 4. Fase 1 — MVP vendible (marzo – abril 2027)

### Objetivo

Convertir la beta en producto que se puede cobrar: onboarding autoservicio, planes activos, stock simple, margen real y soporte organizado. Aprovechar la cosecha gruesa 2026/27 y el cierre de campaña fina/gruesa como casos reales.

### Entregables

**Producto**
- **Cobro y licencias:** integración de pagos (Mercado Pago Suscripciones o similar), activación/renovación automática de plan, estados de licencia (prueba, activo, vencido, mora), facturación básica/recibo.
- **Planes:** Gratis (Campo Único acotado), Pro (uso razonable), Asesor/Empresa (a medida o checkout asistido). Prueba Pro de 30 días una sola vez.
- **Stock simple:** catálogo de productos/insumos, compras, existencias por depósito, descuento automático al plantar/aplicar/fertilizar, alerta de mínimo.
- **Margen/ingresos:** carga de ventas/precio de grano (manual o pizarra BCR si se integra), costo total, ingreso, margen bruto y rentabilidad por lote/cultivo/campaña; corregir el precio fijo.
- **Reportes:** PDF de cierre con marca blanca, comparativa entre campos, reporte de aplicaciones y cosecha; exportación Excel/CSV.
- **Portal de solo lectura** para que el asesor comparta el campo/campaña con su cliente (link/rol).
- **Operación:** panel de SuperAdmin para soporte (licencias, uso, cupos), emails transaccionales (bienvenida, vencimiento, recibo).

**Crecimiento y contenido**
- Landing definitiva con precios y checkout; demo interactiva o video de 2 minutos.
- 5–8 piezas de contenido núcleo: guía de cierre de campaña, plantilla Excel de labores/gastos, calculadora de margen/cierre, comparativa vs Excel, comparativa vs Surco/SIMA/Auravant (honestas y con fecha).
- Fichas en ComparaSoftware/Capterra/Product Hunt; Google Search Console con primeras métricas.

**Validación**
- Primeros 10–20 clientes pagando (beta fundador con descuento).
- Entrevistas de activación y abandono; medir tiempo hasta primer valor (primer PDF).

### Criterio de salida (gate)

- [ ] Al menos 10 clientes pagando (o 15 design partners con al menos 8 pagos).
- [ ] Checkout y renovación funcionando sin intervención manual.
- [ ] >70% de cuentas activas generaron al menos un PDF de cierre.
- [ ] Margen bruto por tenant medido y positivo (o plan de ajuste claro).
- [ ] Soporte con documentación/videos y tiempo de respuesta definido.

### Métricas

- Activación: % de registros que llegan a primer PDF en 14 días.
- Free → Pro: tasa y motivo de no conversión.
- MRR/ARR incipiente; ticket promedio; costo por tenant.
- Tickets de soporte por cliente/mes.

---

## 5. Fase 2 — Lanzamiento comercial campaña 2027/28 (mayo – julio 2027)

**Plan operativo:** `plans/plan-fase-2-2026-12-25.md` — olas 0–7, matriz de paridad competitiva y checklist must-have. **Regla:** no se lanza sin cubrir al menos lo mismo que la competencia en captura WhatsApp/voz/foto+IA, alertas proactivas/push, órdenes de trabajo/contratistas/SENASA, export contable/ARCA, integraciones (con fallback) y white label/cartera/portal del productor.

### Objetivo

Salir al mercado en la ventana de pre-siembra 2027/28 con el mensaje de cierre de campaña + labores simples, captura WhatsApp/IA, stock y una operación comercial mínima pero repetible.

### Entregables

**Producto**
- **Captura por WhatsApp** (API de WhatsApp Business o proveedor): texto, audio con transcripción e IA para estructurar la labor (lote, tipo, producto/dosis, costo) con confirmación del usuario; fallback a carga manual.
- **Asistente/IA acotado:** consultas simples ("¿cuánto gasté en el lote 3?", "¿qué falta cargar?"), resumen de campaña, extracción de datos de PDFs/fotos (análisis de suelo/remitos) con confirmación; cupos por plan y control de costos.
- **Alertas:** clima/heladas, lluvia acumulada, vencimientos/recordatorios; notificaciones por email/WhatsApp según cupo.
- **Asesor/Empresa:** gestión multi-cliente, white label (logo/colores en PDF y portal), roles avanzados, exportación de datos y API key.
- **Integraciones selectivas:** importación de mapas de John Deere Operations Center / FieldView (o CSV/Shapefile), pizarra BCR, exportación contable/ARCA (CSV/PDF para el contador; facturación electrónica solo si se decide como add-on).
- **App/PWA:** mejoras de offline, carga rápida, notificaciones push si aporta; evaluar wrapper/tienda solo si los usuarios lo piden (no bloquear el lanzamiento por una app nativa).

**Comercial y marketing**
- Precios públicos en la web (ARS con referencia USD + descuento anual), FAQ y política de uso razonable.
- SEO: páginas de cierre de campaña, comparativas, calculadoras; blog con 2–4 notas/mes; GEO con `llms.txt`, schema, FAQ, reseñas y menciones.
- Canal asesor: programa de referidos/comisión o descuento, 3–5 agronomías/asesores socios, webinars/charlas con cooperativas o cámaras.
- Casos de éxito con números reales de la campaña 2026/27 (anonimizados si hace falta).
- Presencia en Expoagro/Agroactiva o eventos regionales si el presupuesto lo permite.

### Criterio de salida (gate)

- [ ] 25–50 clientes pagando; al menos 5 cuentas Asesor/Empresa o cooperativas.
- [ ] Conversión free→paid medida; canal asesor generando al menos 30% de los altas.
- [ ] Costo variable (WhatsApp/IA/satélite/PDF) bajo control por plan.
- [ ] 20+ prompts de GEO monitoreados mensualmente; marca apareciendo en al menos 2 motores de IA para consultas de nicho.
- [ ] Operación de soporte y onboarding documentada; NPS o satisfacción medida.

### Métricas

- Altas free, activación, conversión a pago, churn mensual.
- MRR/ARR; margen bruto por plan.
- Tráfico orgánico y referidos; citas en IA; CAC por canal.

---

## 6. Fase 3 — Consolidación agrícola (agosto – diciembre 2027)

### Objetivo

Retener y expandir: que el cierre de campaña 2027/28 sea una rutina para los clientes, que los asesores escalen su cartera y que el negocio tenga métricas sanas para decidir ganadería.

### Entregables

**Producto**
- **White label completo** para asesores/agronomías: subdominio o marca, portal del productor, plantillas de informes, gestión de cartera de clientes.
- **Benchmark anónimo** (opt-in): comparativas de costo/ha, rinde y margen entre clientes similares (tipo mini-DAT), con cuidado de privacidad y consentimiento.
- **Prescripción/ambientes básicos** o integración con Auravant/GeoAgro/FieldView para no construir precisión avanzada.
- **Integraciones de maquinaria** más profundas (mapas de rinde, siembra, aplicaciones) y exportación contable/ARCA completas.
- **Reportes ejecutivos:** PDF de cierre con gráficos, comparativa campaña vs. campaña anterior, resumen para socio/banco/inversor.
- **Confiabilidad:** observabilidad, pruebas E2E, performance, backups, plan de continuidad; revisión de seguridad anual.

**Comercial**
- Plan anual con descuento; renovaciones y expansión (más campos, add-ons, packs de IA/WhatsApp).
- Alianzas con cooperativas, distribuidores, estudios contables y Agrofy/medios.
- Contenido: casos de cierre de campaña 2027/28, webinar de cierre, calculadora actualizada con datos de la campaña.
- Evaluar pricing por hectárea/valor para cuentas grandes y on-premise para empresas que lo pidan.

### Criterio de salida (gate)

- [ ] 75–150 clientes pagando (o MRR objetivo definido con el fundador).
- [ ] Retención/renewal aceptable (definir objetivo, ej.: >80% de renovación anual; churn mensual bajo).
- [ ] Margen bruto positivo después de costos variables y soporte.
- [ ] Al menos 10 cuentas Asesor/Empresa o 2 cooperativas/grupos usando white label.
- [ ] Cierre de campaña 2027/28 generado por >60% de clientes activos.
- [ ] Producto agrícola estable: sin P0/P1 abiertos, deuda técnica controlada y roadmap agrícola priorizado.

### Métricas

- Renovación anual, expansión de ingresos (NRR), churn.
- Margen bruto por tenant y por plan.
- Uso de cierre de campaña y reportes por cliente.
- Satisfacción (NPS/CSAT) y tickets por cliente.

---

## 7. Fase 4 — "Agro completo" y gate ganadero (enero – marzo 2028)

### Objetivo

Cerrar el alcance agrícola priorizado y decidir con evidencia si se inicia ganadería. **No es una fecha automática: es un gate.**

### Checklist de "agro completo" (para habilitar ganadería)

- [ ] Labores agrícolas completas y estables (siembra, pulverización, fertilización, cosecha, riego, monitoreo, suelo, acopio, otras).
- [ ] Stock/insumos, compras y descuento automático funcionando.
- [ ] Costos, ingresos, margen bruto y cierre de campaña con precio real/BCR confiables.
- [ ] Móvil/offline, WhatsApp/IA y PDF con marca funcionando con buena adopción.
- [ ] Integraciones clave (maquinaria/importación de mapas, exportación contable/ARCA, clima/satélite) estables.
- [ ] Multi-asesor/white label y portal del productor operativos.
- [ ] Números del negocio: clientes pagando, renovación, margen bruto, soporte bajo control.
- [ ] Al menos 10 clientes mixtos (agrícola-ganaderos) pidiendo ganadería y 3–5 design partners ganaderos dispuestos a co-diseñar/pagar beta.

### Si el gate NO se cumple

- No iniciar ganadería. Seguir profundizando agrícola (benchmark, prescripción/integraciones, automatizaciones, nuevos cultivos/regiones, eficiencia de soporte) y revisar el gate cada trimestre.

### Si el gate SÍ se cumple

- Discovery ganadero (4–6 semanas): entrevistas a productores mixtos, ganaderos puros, asesores y veterinarios; definir alcance MVP y pricing; validar con 3–5 design partners.
- Definir arquitectura: reutilizar `Campo`/`Lote` (evaluar `Potrero`), multi-tenant/RLS en todas las entidades nuevas, roles, reportes y mobile.
- Plan de 8–12 semanas para MVP ganadero + beta en una temporada.

### Métricas del gate

- Clientes pagando, renovación, margen bruto, tickets de soporte, adopción de cierre de campaña, evidencia de demanda ganadera (entrevistas, cartas de intención, preventas).

---

## 8. Fase 5 — Expansión ganadera (2028, después del gate)

> Esta fase se detalla a alto nivel. Se refinará con el discovery de la Fase 4. **No ejecutar antes de cumplir el gate.**

### 8.1 Alcance MVP ganadero

- **Mapa compartido:** campos y potreros; superficie, ubicación, croquis; reutilizar el mapa satelital existente.
- **Rodeo:** categorías (vaca, vaquillona, novillo, ternero, toro), stock por potrero y categoría, movimientos entre potreros, altas/bajas/ventas/mortandad.
- **Sanidad:** vacunaciones, tratamientos, campañas, carencias, historial por animal/tropa; exportación/registro para SENASA.
- **Reproducción:** tactos, servicios, preñez, partos, destete, genealogía básica (madre/cría).
- **Pesajes:** individuales o por tropa, evolución y ganancia diaria; importación CSV; integración con bastón/lector de caravanas más adelante.
- **Alimentación:** raciones/tropas, consumo y descuento de stock (enlazado a insumos).
- **Economía ganadera:** compras/ventas, costos por cabeza/tropa, margen por actividad, precios de mercado (Cañuelas/Liniers/ROSGAN) y dólar.
- **Reportes:** stock a una fecha, evolución, sanidad, reproducción y resultado económico; PDF con marca y portal del productor (reutilizar).
- **Carga:** por web/móvil/WhatsApp con audio/foto (reutilizar la infraestructura agrícola).

### 8.2 Fuera de alcance del MVP ganadero

- Contabilidad completa, sueldos, feedlot avanzado, tambo, trazabilidad blockchain, integración con todas las marcas de balanzas/lectores desde el día 1. Integrar por CSV/importación y sumar partners después.

### 8.3 Plan indicativo

| Etapa | Duración | Entregables | Gate |
|---|---|---|---|
| Discovery y diseño | 4–6 semanas | Entrevistas, alcance, modelo de datos, pricing, 3–5 design partners | Alcance firmado y cartas de intención/preventas |
| MVP beta | 8–12 semanas | Rodeo, potreros, movimientos, sanidad, reproducción, pesajes, reportes básicos, multi-tenant/RLS | 5–10 campos ganaderos reales cargados; sin fugas entre licencias |
| Beta de temporada | 3–6 meses | Carga móvil/WhatsApp, export SENASA, economía ganadera, feedback | Retención y uso semanal; casos de éxito |
| Lanzamiento | Siguiente ventana comercial | Planes Ganadería / Mixto (add-on sobre Pro/Asesor), marketing y partnerships | Clientes pagando y margen positivo |

### 8.4 Riesgos específicos de ganadería

- Competidores con años en el rubro (Diario de Campo, Ñandú, Potrerito, Tambero, GanaderiAPP, Vacuno, MiCampoDigital, ProCampo.ar).
- Complejidad por animal, requisitos SENASA y mayor intensidad de soporte.
- Distracción del negocio agrícola: mantener equipo/roadmap separado o al menos un responsable claro.
- Mitigación: design partners, alcance acotado, reutilización máxima de la base agrícola, no prometer ERP ganadero completo.

---

## 9. Backlog priorizado (12 meses, foco agrícola)

### Must (imprescindible para vender)

- Cierre P0 de seguridad/UAT + rotación de secretos + backups/monitoreo.
- Marca RindeCampo unificada + dominio + marca registrada.
- PWA móvil/offline para labores y gastos.
- PDF de cierre de campaña compartible con marca del asesor.
- Precio de grano configurable / margen real + ingresos.
- Importación Excel/KML/GeoJSON.
- Planes Gratis/Pro/Asesor + cobro (Mercado Pago/suscripción) + licencias.
- Landing + precios + ayuda + contenido núcleo de cierre de campaña.
- Stock simple de insumos + compras + descuento automático.
- Multi-tenant/RLS y tests para todas las entidades nuevas.

### Should (necesario para competir en 2027)

- Captura por WhatsApp (texto/audio/foto) con IA y confirmación.
- Portal de solo lectura para el productor/cliente del asesor.
- White label del asesor (logo/colores/plantillas).
- Alertas de clima/heladas/lluvia/recordatorios.
- Exportación contable/ARCA (CSV/PDF para contador).
- Importación de mapas John Deere/FieldView; pizarra BCR.
- Comparativa entre campos/campañas y reporte ejecutivo.
- Fichas en directorios, reseñas, `llms.txt`, schema, monitoreo GEO.
- Programa de referidos/asesores.

### Could (deseable si sobra capacidad)

- Prescripción/ambientes básicos o integración con Auravant/GeoAgro.
- Asistente IA conversacional más amplio y lectura de PDFs de laboratorio/remitos.
- App nativa/en tiendas (solo si la PWA no alcanza).
- Benchmark anónimo entre clientes (opt-in).
- Facturación electrónica ARCA integrada (posible add-on).
- On-premise/dedicado para cooperativas/empresas.

### Won't (explícitamente fuera de foco en 12 meses)

- Ganadería (hasta gate de Fase 4).
- Contabilidad general, sueldos, RRHH, tambo, feedlot.
- Competir en agricultura de precisión avanzada (prescripciones complejas, hardware, mapas de rendimiento propios) o en maquinaria.
- Marketplace de insumos/granos.
- Expansión a otros países antes de validar Argentina.

---

## 10. Plan técnico resumido

### 10.1 Reutilizar / extender el modelo actual

- Entidades existentes: `Campo`, `Lote`, `Campania`, `CicloCultivo`, `Cultivo`, `Variedad`, `EstadoFenologico`, actividades (`Siembra`, `Pulverizacion`, `Fertilizacion`, `Cosecha`, `Riego`, `Monitoreo`, `AnalisisSuelo`, `Acopio`, `OtraLabor`), `Gasto`, `RegistroClima`, `ReporteCierreCampania`.
- Nuevas entidades previsibles: `Insumo`/`Producto`, `Deposito`, `MovimientoStock`, `Compra`, `Venta`/`Ingreso`, `PrecioGrano`/`Cotizacion`, `InvitacionPortal`/`AccesoCliente`, `PlanSuscripcion`/`Suscripcion`, `UsoMedido`/`Cupo`, `MarcaAsesor`/`ConfiguracionWhiteLabel`, `Notificacion`, `IntegracionMapa`.
- Todas las entidades de negocio deben implementar `ITenantEntity` (o contrato que corresponda), pasar los tests de arquitectura de tenancy y tener tests de service (aislamiento por licencia, campaña, not found, validación, auditoría).

### 10.2 Arquitectura de captura móvil/offline

- PWA con Service Worker + IndexedDB para cola de operaciones offline; sincronización idempotente con endpoints dedicados; resolución de conflictos simple (última escritura/versión) y feedback claro al usuario.
- Endpoints JSON autenticados por cookie/antiforgery (mismo esquema actual) o token de dispositivo; respetar CSRF y aislamiento.
- Diseño mobile-first: "Nueva labor" en 2–3 pantallas, valores por defecto por lote/campaña, cámara/GPS opcionales.

### 10.3 WhatsApp / IA

- Proveedor: WhatsApp Business Cloud API (Meta) o BSP; número dedicado; webhook con validación de firma; mapeo de teléfono a usuario/licencia con verificación.
- IA: transcripción de audio + extracción estructurada con salida JSON validada; **siempre confirmar antes de guardar**; registrar consumo por tenant para cupos y costos.
- Fallback si falla IA/WhatsApp: carga manual y notificación; no bloquear la operación.

### 10.4 Pagos y suscripciones

- Mercado Pago Suscripciones (o alternativa local) + webhooks; estados de licencia: `Trial`, `Activa`, `Vencida`, `Suspendida`; período de gracia; facturación/recibo por email.
- Cupos y "uso razonable": contadores por tenant (ha, campos, lotes, usuarios, PDFs, mensajes WhatsApp, tokens IA, tiles satélite); panel admin para ver consumo y ajustar planes.
- Precios en ARS con referencia USD oficial y actualización periódica; descuento anual.

### 10.5 SEO/GEO técnico

- Sitio público separado del app (mismo dominio/subdominio), server-rendered, rápido y mobile-first.
- `sitemap.xml`, `robots.txt`, `llms.txt`, schema `Organization`/`SoftwareApplication`/`FAQPage`/`Article`, `sameAs` a redes y directorios, `hreflang es-AR`.
- Analítica con eventos de conversión (registro, primer campo, primera labor, primer PDF, upgrade).

### 10.6 Calidad y seguridad

- CI obligatorio: build, unitarios, integración SQL/RLS, `dotnet list package --vulnerable`, gitleaks, E2E estático y smoke cuando haya ambiente.
- Revisión de seguridad antes de lanzar pagos y captura WhatsApp/IA.
- Logs y métricas de disponibilidad; alertas de error; backups automáticos con prueba de restore.

---

## 11. KPIs y tablero de control

### North Star

**Campos activos con al menos un cierre de campaña generado en los últimos 12 meses.**

### Métricas por etapa

| Área | Métrica | Objetivo inicial (a validar) |
|---|---|---|
| Adquisición | Registros free/mes; costo por alta (CAC) | Creciente y sostenido; CAC recuperado en < 6 meses |
| Activación | % que carga campo + 5 labores + 1 PDF en 14 días | > 40–50% |
| Conversión | Free → pago | > 5–10% (medir realidad del agro) |
| Ingresos | MRR/ARR; ticket promedio; expansión | Según plan financiero |
| Retención | Renovación anual; churn mensual; NRR | Renovación > 80%; churn bajo |
| Producto | Labores/semana por campo activo; % cierres generados | Cierre > 60–70% de activos en campaña |
| Rentabilidad | Margen bruto por tenant/plan | > 70–80% (SaaS) tras costos variables |
| Soporte | Tickets/cliente/mes; tiempo de respuesta | Bajo y decreciente; docs/videos |
| SEO/GEO | Clics orgánicos; tráfico IA; citas en motores | Crecimiento mensual; marca citada en consultas núcleo |
| Calidad | Uptime; errores; incidentes de seguridad | > 99,5%; cero P0/P1 |

### Ritual de seguimiento

- **Semanal:** tablero de producto/ventas/soporte; revisar bloqueantes.
- **Quincenal:** demo interna + revisión de backlog y feedback de clientes.
- **Mensual:** revisión de KPIs, costos por tenant, SEO/GEO (prompts IA), pricing.
- **Trimestral:** actualizar `analisis-competitivo-y-estrategia.md` y esta hoja de ruta; revisar gate de ganadería.

---

## 12. Riesgos de ejecución y mitigación

| Riesgo | Señal temprana | Mitigación |
|---|---|---|
| Retraso por seguridad/UAT | P0 sigue abierto en febrero | Dedicar foco exclusivo; no iniciar features nuevas hasta cerrar |
| Poca conversión free→paid | Muchos registros, pocos PDFs/upgrades | Revisar activación y propuesta; el free debe llevar al "aha" del cierre; onboarding asistido |
| Costos variables altos (IA/WhatsApp) | Margen bruto cae | Cupos, add-ons, cache, límites por plan, revisión mensual |
| Competidor copia cierre de campaña | Anuncios de SIMA/Albor/AgerSoft | Velocidad, marca, comunidad de asesores, casos y partnerships |
| Estacionalidad | Ventas caen mar–abr | Beta/design partners; contenido evergreen; foco cierre fina; caja para temporada baja |
| Dependencia de un canal | Un partner concentra altas | Diversificar asesores, cooperativas, SEO y referidos |
| Distracción con ganadería | Pedidos de clientes mixtos antes del gate | Responder con roadmap transparente; no abrir desarrollo hasta gate |
| Pérdida de foco por features satelitales | Backlog lleno de pedidos de precisión | Integrar con Auravant/GeoAgro/FieldView; decir no a hardware/prescripción avanzada |

---

## 13. Próximos 10 pasos (diciembre 2026 – enero 2027)

1. **Verificar y reservar RindeCampo:** NIC.ar (`.com.ar/.com/.lat`), INPI (clases 9/42/35), handles de redes. Definir tagline "Que tu campo rinda cuentas".
2. **Cerrar P0.1:** rotación/purga de secretos, key ring y UAT; dejar staging/producción con backups y monitoreo.
3. **Unificar marca** en UI, PDFs, emails, manifest, appsettings y legales (reemplazar AgroLab/AgroForm).
4. **Definir alcance exacto del plan Gratis** (hectáreas/lotes/usuarios/PDF) y de los planes Pro/Asesor; validar precios con 10–15 entrevistas.
5. **Construir la landing inicial** con lista de espera/demo y formulario de entrevista; publicar `llms.txt` y página `/ia`.
6. **Priorizar el MVP móvil/offline** (PWA): historia de usuario "cargar una labor en < 60 segundos desde el lote".
7. **Hacer compartible el PDF de cierre** y agregar marca configurable del asesor.
8. **Reemplazar el precio fijo del margen** por precio configurable por campaña/cultivo (con carga manual o BCR).
9. **Reclutar 5–10 design partners** (asesores y productores) para usar la beta en el cierre de campaña fina 2026/27.
10. **Reescribir `plans/landing-page-plan.md`** o marcarlo como superseded; alinear todo el material con RindeCampo y esta hoja de ruta.

---

## 14. Gobernanza del documento

- **Dueño:** fundador/product owner.
- **Revisión:** quincenal en lo operativo; mensual en KPIs; trimestral en estrategia y gate ganadero.
- **Regla de cambio:** toda decisión de alcance, precio o fase se registra acá con fecha y motivo; no se cambia el foco sin actualizar el análisis competitivo si corresponde.
- **Documentos relacionados:** `docs/producto/analisis-competitivo-y-estrategia.md`, `version.md`, `docs/seguridad/auditoria-2026-12.md`, `docs/produccion/uat-go-live.md`, `plans/plan-cierre-produccion-2026-12.md`.

