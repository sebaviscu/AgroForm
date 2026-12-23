# Plan de ejecución — Fase 0: Fundaciones y beta cerrada

- **Fecha:** 22 de diciembre de 2026
- **Estado:** en ejecución
- **Hoja de ruta marco:** `docs/producto/hoja-de-ruta.md` (Fase 0, sección 3)
- **Estrategia y contexto:** `docs/producto/analisis-competitivo-y-estrategia.md`
- **Objetivo:** pasar de "suite verde en el repo" a un producto desplegable, usable con datos reales por 5–10 design partners y con precio validado. **No vender a escala todavía.**
- **Regla de salida:** no se inicia la Fase 1 (cobro, planes pagos, stock) hasta cumplir el gate de la sección 9.
- **Configuración local:** los `AgroForm.Web/appsettings*.json` reales están ignorados por Git; la única plantilla versionada es `AgroForm.Web/appsettings.example.json`. No commitear secretos ni archivos de configuración local.

> **Leyenda de estados:** `Hecho` · `En curso` · `Pendiente` · `Bloqueado externo` (requiere acción del owner o de un tercero).

---

## 1. Estado actual al 22/12/2026

### Hecho

- **Sub-etapa 0.1 (código) — Identidad y presencia base** (commit `f711407`):
  - Marca **RindeCampo** unificada en UI, login, registro, layout, menú, PDFs, emails, manifest, `appsettings.Development.json`, tests y documentación viva.
  - Landing pública reescrita con posicionamiento "Que tu campo rinda cuentas", planes tentativos, FAQ, `schema.org`, `llms.txt`, `robots.txt`, `sitemap.xml`, página pública de privacidad y botón **Ingresar** arriba a la derecha hacia `/Access/Login`.
  - `plans/landing-page-plan.md` marcado como superseded.
- **Avances de seguridad/operación** (commits `22c4122`, `e99fe4b`):
  - `appsettings*.json` reales ignorados por Git; plantilla `appsettings.example.json` versionada.
  - Key ring local regenerado (carpeta `keys/` ignorada por Git).
  - DataProtection fail-closed en producción, headers de seguridad/HSTS, CSP en `Report-Only`, endurecimiento de login, cuota de caché de tiles, gate de vulnerabilidades y dependabot en CI.
  - `PublishProfiles_UsanNet10` tolera checkout limpio sin publish profiles locales.
- **Base de tests:** build con 0 errores; suite unitaria 1329/1329; integración SQL/RLS 50/50; JS 89/89 (según último registro en `version.md`).

### Pendiente / bloqueado externo

- Verificación y registro de dominio/marca/redes y definición de WhatsApp/dominio para Resend (owner).
- P0.1: rotación/purga de secretos históricos y key ring de producción, UAT y staging (owner + desarrollo).
- Producto mínimo de Fase 0: PWA móvil/offline, PDF de cierre compartible con marca, precio de grano configurable, importación Excel/KML, onboarding y límites del plan Gratis.
- Validación comercial: entrevistas, design partners y definición de precios.

---

## 2. Sub-etapas de Fase 0 (resumen)

| Sub-etapa | Qué resuelve | Estado | Responsable | Esfuerzo indicativo | Depende de |
|---|---|---|---|---|---|
| **0.1** Identidad, marca y presencia base | Nombre RindeCampo, landing, botón Ingresar, SEO/GEO base, privacidad | `Hecho` (código) / `Bloqueado externo` (dominio, INPI, redes, WhatsApp, Resend) | Dev + owner | 2–3 días (resto externo) | — |
| **0.2** Seguridad y operación para beta | P0.1, staging/producción, backups, UAT, CSP enforcement/SRI, API keys por licencia | `Parcial` (código API keys/grants/health/CSP/self-host hecho; operación/UAT del owner pendiente) | Owner + dev | 5–8 días | 0.1 (dominio/config) |
| **0.3** PWA móvil/offline | Cargar labores y gastos desde el celular sin señal y sincronizar | `Hecho` (revisado) | Dev | 5–8 días | 0.2 staging mínimo |
| **0.4** Cierre compartible + marca del asesor | Link público read-only (resumen + PDF) con token, expiración y revocación; marca por licencia | `Hecho` (revisado) | Dev | 3–5 días | 0.3 o en paralelo |
| **0.5** Precio de grano configurable / margen real | Reemplazar precio fijo por precio por campaña/cultivo y calcular margen real | `Hecho` (revisado) | Dev | 3–4 días | 0.1 |
| **0.6** Importación de campos/lotes | CSV/Excel y KML/GeoJSON con vista previa y validación | `Hecho` (revisado) | Dev | 3–4 días | 0.5 |
| **0.7** Onboarding + límites plan Gratis | Checklist guiado y límites server-side del plan gratuito | `Hecho` (revisado) | Dev + owner | 2–3 días | 0.5, decisión de límites |
| **0.8** Validación comercial y design partners | Entrevistas, métricas de landing, 5–10 design partners, precios y costos por tenant | `En curso` (landing lista) | Owner | continuo | 0.1 |
| **0.9** Gate Fase 0 y arranque Fase 1 | Cierre formal de checklist, evidencia y decisión go/no-go | `Pendiente` | Owner + dev | 1–2 días | 0.1–0.8 |

**Estimación total restante (1 dev + owner a tiempo parcial):** 4–6 semanas hasta el gate, supeditado a las acciones externas y a la disponibilidad de design partners.

---

## 3. Sub-etapa 0.1 — Identidad, marca y presencia base

**Estado:** código `Hecho`; quedan acciones externas.

- [x] Unificar marca a **RindeCampo** en UI, login, registro, layout, menú, PDFs, emails, manifest, `appsettings.Development.json`, tests y docs vivas.
- [x] Reescribir landing inicial con propuesta "Que tu campo rinda cuentas", funcionalidades reales, planes tentativos, FAQ y schema.org.
- [x] Agregar botón **Ingresar** arriba a la derecha enlazando a `/Access/Login` y actualizar enlace del footer.
- [x] Agregar `llms.txt`, `robots.txt`, `sitemap.xml` y `privacidad.html`.
- [x] Marcar `plans/landing-page-plan.md` como superseded.
- [ ] **Externo:** verificar y registrar `rindecampo.com.ar` (y `.com`/`.lat` como defensivos) en NIC.ar.
- [ ] **Externo:** búsqueda de anterioridades y registro de marca en INPI (clases 9, 42, 35).
- [ ] **Externo:** reservar handles en Instagram, LinkedIn, YouTube, TikTok y X.
- [ ] **Externo:** definir número de WhatsApp comercial y dominio verificado para Resend (`FromAddress`/`FromName`).
- [x] Crear página `/ia/` (resumen para asistentes) y enlazarla desde `llms.txt`/landing/sitemap.
- [ ] **Externo/owner:** configurar Google Search Console y Bing Webmaster en el dominio real.
- [ ] Revisar términos y política de privacidad con criterio legal antes de abrir la beta al público.

**Criterio de cierre:** dominio y marca registrados/iniciados; configuración de email/WhatsApp definida; SEO base publicado en el dominio real.

---

## 4. Sub-etapa 0.2 — Seguridad y operación para beta

**Estado:** `Parcial` — código de endurecimiento y API keys/grants/health/CSP completado; restan tareas operativas/UAT del owner.

### 4.1 Bloqueantes operativos (P0.1 y staging)

- [ ] **Externo/owner:** rotar todas las credenciales históricas (SQL, Copernicus, `Automation:ApiKey`, Resend) y el key ring de producción.
- [ ] **Externo/owner:** purgar del historial Git los secretos y key ring antiguos (`git filter-repo`/BFG), forzar clones nuevos y habilitar gitleaks full-history recién después de la purga.
- [ ] **Externo/owner:** cargar la nueva `Automation:ApiKey` en `appsettings.Development.json` local y en el entorno de staging/producción (sin commitear).
- [ ] Provisionar staging con HTTPS, base separada, RLS (`agroform_app`/`agroform_system`), scripts SQL aplicados y `sp_labores.sql`.
- [ ] Configurar `DataProtection:KeysPath` absoluto, fuera del content root y con ACL/cifrado; backups automáticos y restore probado.
- [ ] Configurar logs/monitoreo/alertas mínimas y `AllowedHosts`/CORS reales.
- [ ] Ejecutar UAT según `docs/produccion/uat-go-live.md` con el juego de datos mínimo (2 licencias, usuarios A/B, campos, lotes, labores, reportes, CSRF, aislamiento, backups/restore). Registrar evidencia y tratar cualquier fallo de aislamiento como S1 bloqueante.
- [ ] Ejecutar `Script SQL/verificar_superadmin_consistencia.sql` (solo lectura) y decidir remediaciones con el owner.

### 4.2 Endurecimiento P1/P2 (priorizar lo que bloquea beta)

- [x] Pasar CSP de `Report-Only` a enforcement, extraer scripts inline con nonce/hash y agregar SRI/versiones fijas de CDN (Bootstrap, jQuery, Toastr, DataTables, SweetAlert, Select2, Choices, Phosphor). → Resuelto con self-host + CSP enforce (`script-src 'self'`).
- [x] API keys por licencia con hash, rotación y scoping para automatización/satélite; rate limits/cuotas en endpoints costosos. → `ApiKeyLicencia`/`ApiKeyService`/`ApiKeyController`, scoping satélite y `SqlConnectivityHealthCheck` implementados y revisados.
- [x] Grants RLS por tabla y FKs compuestas pendientes (`CicloCultivos`/padres opcionales) según deuda P1 documentada. → Grants por tabla + `EsPlanGratuito`/índice de cierre en migración; deuda residual documentada.
- [ ] MFA, reset de contraseña con tokens de un solo uso, auditoría administrativa y pentest: planificar para post-beta o antes de clientes pagos grandes (P2).
- [ ] Definir política de backups/restore y rotación de secretos documentada en runbooks (`docs/produccion/`). (Documentada; falta ejecución/evidencia en staging.)

**Criterio de cierre:** P0.1 con evidencia de rotación/purga; staging con UAT aprobada y sin fallos S1; backups/restore probados; configuración de producción validada.

---

## 5. Sub-etapa 0.3 — PWA móvil/offline (MVP de captura en el campo)

**Estado:** `Hecho` (revisado en 2 pasadas por `agroform-reviewer`: 3 altos, 3 medios y 3 bajos corregidos). Implementación: `docs/producto/implementacion-0.3-pwa-offline-2026-12-22.md`.

**Alcance mínimo**

- [x] Service Worker con precache de shell/estáticos y estrategia de actualización (`sw.js` real + `offline-sw-core.js`, network-first con fallback para `/Offline/Index`, sin cachear API/privados/POST).
- [x] Cola offline en IndexedDB (fallback localStorage) para altas de labores y gastos, con `claveIdempotencia` y reintento al volver la señal; mutaciones atómicas multi-pestaña y errores de cuota propagados.
- [x] Pantallas mobile-first para cargar siembra, pulverización, fertilización, cosecha y gasto, con defaults por lote/campaña, catálogos, unidades y validaciones.
- [x] GPS opcional (coordenadas agregadas a observación; `geolocation=(self)`). **Foto opcional diferida** documentada (requiere adjuntos backend).
- [x] Sincronización autenticada con cookies/CSRF (`csrfToken` en memoria desde `/Offline/Datos`) y tenant; idempotencia atómica transaccional + índice único `(IdLicencia, Tipo, ClaveIdempotencia)`; feedback pendiente/sincronizado/error.
- [x] Indicador de estado offline/online y de elementos pendientes de sincronizar.
- [x] Tests: unitarios JS de cola/lógica/SW, unitarios backend/controllers, integración SQL/RLS/EF (incluido `/Offline/Datos` real y concurrencia multi-contexto), E2E estático/list y cobertura 100% del código nuevo/modificado. **Prueba manual en celular real pendiente en beta/0.8.**

**Criterio de aceptación:** un usuario puede cargar una labor completa desde el celular en **menos de 60 segundos**, sin señal, y al volver la conexión queda registrada una sola vez, en la licencia y campaña correctas. **Cumplido en lógica/tests; medición manual con usuarios pendiente en beta.**

**Riesgos a cuidar:** no cachear datos sensibles de otra licencia; limpiar cola al cerrar sesión/login; no romper CSRF; no duplicar labores por reintentos.

---

## 6. Sub-etapa 0.4 — PDF de cierre compartible y marca del asesor

**Estado:** `Hecho` (revisado por `agroform-reviewer`: 0 bloqueantes, 5 observaciones bajas corregidas). Implementación: `docs/producto/implementacion-0.4-cierre-compartido-2026-12-22.md`.

**Decisiones cerradas con el usuario (22/12/2026):**
- El link público abre una **página de resumen de solo lectura** (sin login) con botón para **descargar el PDF**; token aleatorio guardado hasheado, expiración configurable con default **30 días** (opciones de UI 7/30/90), **revocable**, `noindex`/`no-store`, sin filtrar datos de otra licencia/campaña.
- **Marca del asesor por licencia**, configurable por Administrador: nombre comercial, email/teléfono opcionales y logo opcional (PNG/JPG/WebP con validación de tamaño/magic bytes). Se aplica al PDF de cierre y al resumen público; sin marca configurada se mantiene el branding RindeCampo.

- [x] Configuración de marca del asesor por licencia: nombre visible, logo y datos de contacto opcionales para el PDF/portal.
- [x] Aplicar la marca en el PDF de cierre de campaña (encabezado/pie) sin romper el footer actual de RindeCampo.
- [x] Link compartible de solo lectura del informe (página resumen + PDF): token aleatorio guardado hasheado, expiración configurable y revocación.
- [x] Endpoint público autenticado por token con aislamiento estricto (no filtra datos de otra licencia/campaña; validar expiración/revocación; headers de caché/seguridad/noindex; sin XSS).
- [x] UI para configurar marca, generar/copiar link, listar links y revocar.
- [x] Tests de seguridad (token inválido/expirado/revocado, IDOR, aislamiento), unitarios de servicio/PDF/controller, integración SQL/RLS y JS.

**Criterio de aceptación:** 3 design partners generan y comparten un cierre de campaña con su marca; el link se revoca y deja de funcionar. **Cumplido en código/tests; validación con design partners pendiente en 0.8.**

---

## 7. Sub-etapa 0.5 — Precio de grano configurable y margen real

**Estado:** `Hecho` (revisado por `agroform-reviewer`, hallazgos corregidos y verificados). Implementación: `docs/producto/implementacion-fase-0-2026-12-22.md`.

- [x] Modelo y esquema SQL (scripts `base_datos.sql` + `migracion_2026_12.sql`): precio de grano por campaña/cultivo o ingreso/venta cargable, con moneda ARS/USD.
- [x] Servicio/UI para cargar/editar el precio o ingreso por campaña/cultivo (sin depender de integración externa en esta etapa). Pantalla nueva `/PrecioGrano/Index` + enlace en menú.
- [x] Reemplazar el precio fijo hardcodeado de `ReportService` (`250.000 ARS/t` / `250 USD/t`) por el precio configurado; si falta precio, mostrar "sin precio configurado" en lugar de un margen engañoso.
- [x] Reporte de cierre usando margen/rentabilidad real; tests unitarios y de integración SQL/RLS para el nuevo dato.
- [x] (Opcional) importación manual de pizarra BCR: no realizada; queda para Fase 1/2.
- [ ] Seguimiento no bloqueante: aplicar la misma lógica de precios configurados a `GetComparativaCamposAsync`/`GetComparativaCamposIntegralAsync` (hoy `null` preexistente).

**Criterio de aceptación:** no queda ningún precio de referencia fijo en el cálculo de margen; un cambio de precio en la UI se refleja en el reporte y en el PDF. **Cumplido y cubierto por tests.**

---

## 8. Sub-etapas 0.6 y 0.7 — Importación y onboarding/límites

### 0.6 Importación de campos y lotes

**Estado:** `Hecho` (revisado por `agroform-reviewer`, hallazgos corregidos y verificados). Implementación: `docs/producto/implementacion-fase-0-2026-12-22.md`.

- [x] Importación CSV/TSV/XLSX de campos y lotes con vista previa, mapeo de columnas y validaciones (superficie, nombres, duplicados, pertenencia a la licencia). XLSX lee la primera hoja del libro.
- [x] Importación KML/GeoJSON de lotes/polígonos con validación de coordenadas y superficie; límite de tamaño; polígonos simples (se rechazan multipolígonos/huecos).
- [x] Confirmación antes de guardar; manejo de errores por fila; atomicidad/compensación; serialización de confirmaciones concurrentes; tests de servicio, seguridad/tenant, integración SQL/RLS y JS. Pantalla nueva `/Importacion/Index` + enlace en menú.

**Criterio de aceptación:** un asesor importa 20 lotes desde Excel/CSV y KML en menos de 5 minutos sin cruzar datos entre licencias. **Cumplido y cubierto por tests; prueba manual con archivos reales pendiente en beta.**

**Deuda documentada:** idempotencia multi-instancia requiere índice único/transacción SQL (el semáforo actual es por proceso); XLSX sin fórmulas/estilos/fechas.

### 0.7 Onboarding guiado y límites del plan Gratis

**Estado:** `Hecho` (revisado en 2 pasadas + corrección de alto residual de navegación `Lote.Campo`). Implementación: `docs/producto/implementacion-0.7-onboarding-limites-2026-12-22.md`.

**Decisión de límites (plan Gratis "Campo Único"):** 1 campo, hasta **200 ha o 10 lotes**, **1 usuario**, **1 PDF de cierre por campaña**; sin WhatsApp/IA ni satélite HD. (A validar con métricas de beta, pero es la regla implementada.)

- [x] Decidir y documentar límites del plan Gratis (1 campo, 200 ha o 10 lotes, 1 usuario, 1 PDF de cierre por campaña, sin WhatsApp/IA/satélite HD).
- [x] Implementar límites server-side (no solo en UI) y mensajes de upgrade; tests de enforcement y aislamiento. `EsPlanGratuito` + `PlanLicenciaService`/`PlanLicenciaLock`; enforcement en Campo/Lote/Usuario/Campania/Importación/PDF; UI muestra `PLAN_LIMIT`.
- [x] Checklist de onboarding en Home/inicio: crear campo → lotes → campaña → primera labor → generar PDF, con progreso y links directos.
- [x] Cuenta self-service: flujo registro → activación → primer campo/campaña verificado con registro público (`EsPlanGratuito=true`); prueba manual en navegador pendiente en beta.

**Criterio de aceptación:** un usuario nuevo completa el flujo mínimo y genera su primer PDF sin ayuda; el plan Gratis no se puede exceder desde la API. **Cumplido en código/tests; validación manual/E2E autenticada pendiente en staging/beta.**

**Deuda documentada:** lock por proceso (multi-instancia requiere SQL); carrera residual entre prevalidación y creación de lotes en `CampaniaController.Update`; sin flujo de pago/upgrade (Fase 1); satélite/IA sin flag de plan aún; preview de importación no advierte límites.

---

## 9. Sub-etapa 0.8 — Validación comercial y design partners

**Estado:** `En curso` (landing lista); depende del owner.

- [ ] Crear guion de entrevistas (`docs/producto/guion-entrevistas.md`): cómo cierran hoy la campaña, tiempo, datos, cuánto pagan y qué les haría cambiar.
- [ ] Realizar 15–20 entrevistas (asesores independientes, productores 100–1.000 ha, 2–3 contratistas) y documentar hallazgos.
- [ ] Medir interés de la landing (registros, solicitudes de demo, consultas por email) y ajustar mensaje/precios.
- [ ] Reclutar 5–10 design partners (asesores/productores) con precio fundador o beta gratuita a cambio de feedback y caso de éxito; usarlos en el cierre de campaña fina 2026/27 y/o gruesa 2026/27.
- [ ] Estimar costo variable por tenant (satélite, clima, PDF, almacenamiento, IA/WhatsApp futuro, soporte) y definir política de uso razonable.
- [ ] Definir precios finales tentativos de Pro y Asesor/Empresa y preparar la landing definitiva de Fase 1.

**Criterio de aceptación:** al menos 10 entrevistas documentadas, 3 hipótesis de precio validadas (disposición a pagar) y 5 design partners comprometidos.

---

## 10. Sub-etapa 0.9 — Gate de salida de Fase 0

**Estado:** `Pendiente`.

- [ ] Deploy estable en staging/producción con backups, monitoreo y HTTPS.
- [ ] UAT y rotación/purga de secretos cerradas; auditoría sin P0 abiertos de código.
- [ ] Marca RindeCampo unificada; dominio y marca registrados/iniciados; configuración de email/WhatsApp definida.
- [ ] 5 design partners cargando labores reales y al menos 3 PDFs de cierre generados y compartidos.
- [ ] Al menos 10 entrevistas documentadas y 3 hipótesis de precio validadas.
- [ ] Tiempo de carga de una labor desde el celular < 60 segundos (medido con usuarios).
- [ ] Revisión de gate con el owner: **go/no-go** a Fase 1 y actualización de `docs/producto/hoja-de-ruta.md`.

---

## 11. Orden de ejecución recomendado (rieles paralelos)

| Riel | Quién | Orden | Notas |
|---|---|---|---|
| **Producto (MVP beta)** | Dev/agente | 0.3 PWA offline → 0.4 PDF compartible → 0.5 precio configurable → 0.6 importación → 0.7 onboarding/límites | Empezar por 0.3 + 0.4; 0.5/0.6/0.7 desbloquean la beta con datos reales |
| **Seguridad/operación** | Owner + dev | 0.2 en paralelo: P0.1/secretos → staging + backups → UAT → CSP enforcement/SRI → API keys por licencia | P0.1 y staging son requisito para usar datos reales de design partners |
| **Comercial** | Owner | 0.8 desde ya: entrevistas + design partners + precio | No esperar a que el producto esté "perfecto" para entrevistar |
| **Cierre** | Owner + dev | 0.9 gate | Actualizar hoja de ruta y `version.md` al cerrar cada sub-etapa |

### Próximos 5 pasos inmediatos

1. **Owner:** verificar/registrar dominio y marca (NIC.ar/INPI/redes) y definir WhatsApp/Resend.
2. **Dev:** implementar **0.3 PWA móvil/offline** (empezando por cola IndexedDB + Service Worker + carga de labor desde el celular).
3. **Dev:** implementar **0.4 PDF compartible con marca del asesor**.
4. **Dev:** implementar **0.7 Onboarding guiado y límites del plan Gratis**.
5. **Owner:** lanzar las primeras 5 entrevistas y definir los límites exactos del plan Gratis, mientras avanza 0.2 (P0.1/UAT/staging).

---

## 12. Dependencias externas y decisiones abiertas

- Dominio/trademark/handles y email/WhatsApp comercial (0.1).
- Proveedor de hosting/staging, base de datos y backups; dominio para Resend y credenciales nuevas (0.2).
- Definición de límites del plan Gratis y precios de lanzamiento (0.7/0.8).
- Design partners dispuestos a cargar datos reales y dar feedback durante el cierre de campaña fina/gruesa (0.8).
- Responsable de UAT/evidencia y ventana de pruebas (0.2/0.9).
- Revisión legal de términos/privacidad antes de apertura pública (0.1).

---

## 13. Seguimiento

- Actualizar las casillas de este plan al cerrar cada tarea/sub-etapa.
- Agregar entrada en `version.md` al finalizar cada tarea, con archivos tocados y verificación real.
- Actualizar `docs/producto/hoja-de-ruta.md` (Estado de avance) cuando se cierre una sub-etapa o cambie una fecha/decisión.
- Revisión semanal de avance y bloqueos; revisar el gate de la sub-etapa 0.9 antes de pasar a Fase 1.

---

## 14. Estrategia de pruebas y cobertura 100%

**Regla general:** toda funcionalidad nueva o modificada en Fase 0 debe tener pruebas **unitarias, de integración y JS** según aplique, y **100% de cobertura de líneas y ramas** sobre el código nuevo/modificado (medida con coverlet/`XPlat Code Coverage` en los proyectos de test). No se acepta como "cubierto" código muerto, ramas defensivas sin test o lógica solo probada manualmente. Los tests deben validar el comportamiento funcional (no solo que compile) y el aislamiento multi-licencia.

### 14.1 Matriz por sub-etapa

| Sub-etapa | Unitarios (xUnit) | Integración (SQL/EF real) | JS (Node tests) | E2E / verificación funcional |
|---|---|---|---|---|
| **0.2 Seguridad/operación** | Políticas de headers/CSP, login, key ring, API keys por licencia, límites de cuota | RLS/grants/consistencia SuperAdmin sobre SQL descartable; migración incremental | Guardas estáticas de JS/HTML sin inline/CDN/fetch | Smoke staging: headers CSP, login, aislamiento, backups/restore; UAT documentada |
| **0.3 PWA móvil/offline** | Servicios/endpoints de sincronización, idempotencia, validaciones | Persistencia real de labores sincronizadas y aislamiento por licencia/campaña | Cola offline (encolar, reintentar, idempotencia, limpieza al logout), Service Worker, estado online/offline, guardas XSS/no fetch | Prueba manual en celular: cargar labor sin señal y sincronizar; carga < 60 s; sin duplicados |
| **0.4 Cierre compartible + marca asesor** | Servicio de tokens (crear/validar/expirar/revocar), marca del asesor, PDF | Tabla de tokens/marca con RLS y aislamiento; expiración/revocación real | Generación/validación de payload, copiar link, revocar, estados de UI | 3 design partners generan y comparten PDF con su marca; link revocado deja de funcionar |
| **0.5 Precio de grano configurable** | `PrecioGranoService` (CRUD, validaciones, unicidad, ARS/USD, tenant), controller (autorización/errores), `ReportService` (con/sin precio, multi-cultivo) | Tabla/RLS/migración + EF real; precio por licencia/campaña/cultivo y reporte con margen real | Validación/formateo ARS/USD, payload y CSRF del JS de precios; guardas estáticas | Configurar precio, generar reporte/PDF y verificar margen; sin precio no muestra margen engañoso |
| **0.6 Importación campos/lotes** | Parseo CSV/TSV/KML/GeoJSON, validaciones de fila/coordenadas/límites, preview vs confirm, tenant/rol, controller | Flujo real de importación con EF/SQL descartable y aislamiento por licencia/campaña | Parseo/preview/resumen en core UMD, manejo de errores, CSRF y guardas estáticas | Importar 20 lotes desde Excel/CSV y KML en < 5 min sin cruzar licencias |
| **0.7 Onboarding + límites plan Gratis** | Servicio de límites (campos/ha/lotes/usuarios/PDF), onboarding, enforcement server-side | Límites con datos reales/RLS y campaña activa; edición concurrente | Checklist/progreso, mensajes de upgrade, API de límites | Usuario nuevo completa registro → campo → campaña → labor → PDF sin ayuda |
| **0.8 Validación comercial** | No aplica código nuevo | No aplica | No aplica | 15–20 entrevistas documentadas, 5–10 design partners, 3 hipótesis de precio |
| **0.9 Gate Fase 0** | Suite completa verde + cobertura 100% de lo nuevo/modificado | Suite de integración verde | `npm run test:js`, `tsc --noEmit`, `playwright test --list`/estático | UAT firmada, smoke staging, evidencia de rotación/purga de secretos, go/no-go |

### 14.2 Comandos de verificación obligatorios por entrega

```powershell
dotnet build AgroForm.sln --nologo
dotnet test AgroForm.Tests/AgroForm.Tests.csproj --nologo
dotnet test AgroForm.Tests.Integration/AgroForm.Tests.Integration.csproj --nologo
cd AgroForm.Tests.E2E
npm run test:js
npm run typecheck
npm run test:list
```

- Para cobertura de la entrega: usar coverlet/`dotnet test --collect:"XPlat Code Coverage"` (o el mecanismo ya configurado en el repo) y reportar líneas y ramas de cada archivo nuevo/modificado. Si una rama no se puede cubrir por código generado por el framework, justificarlo y aislarlo; no desactivar tests.
- Cada subagente que implementa una sub-etapa debe correr los tests focalizados y la suite completa; el **subagente revisor** (`agroform-reviewer`) controla los cambios en modo solo lectura (tenancy, autorización/CSRF, mass assignment, EF, XSS, tests y cobertura faltante) y el orquestador corrige los hallazgos antes de cerrar la sub-etapa.
- No se ejecutan DDL/DML sobre bases existentes ni deploy/commit sin autorización explícita.

---

## 15. Coordinación de subagentes y propiedad de archivos

Para evitar pisadas entre tareas concurrentes:

| Rol / subagente | Sub-etapa / alcance | Archivos propios (exclusivos) | Prohibido tocar |
|---|---|---|---|
| **Backend 0.5** (`agroform-backend`) | Precio de grano configurable + margen real | `AgroForm.Model/PrecioGrano.cs` (nuevo), `AppDbContext.cs`, SQL de la tabla/precio, `ReportService.cs`/`ReportesDto.cs`, `PrecioGrano*` en Business/Web, `Views/PrecioGrano/*` y `js/views/precioGrano*` (nuevos), tests nuevos/afines | Vistas/estáticos existentes (CSP), `version.md`, docs, planes, archivos de 0.6 |
| **Backend 0.6** (`agroform-backend`) | Importación CSV/TSV/KML/GeoJSON | `Importacion*` en Business/Web/Views/JS (nuevos) y tests nuevos | Model/Data/SQL, `ReportService`, vistas/estáticos existentes, archivos de 0.5, `version.md`/docs/planes |
| **CSP/self-host** (agente concurrente externo) | Seguridad frontend / self-hosting | Vistas existentes, `_Layout`, componentes, `wwwroot/lib`, `SecurityHeadersPolicy`, tests estáticos | Backend/model/SQL, `version.md` de otros, archivos nuevos de 0.5/0.6 |
| **Revisor** (`agroform-reviewer`) | Revisión de todos los cambios de la ola | Solo lectura; no edita | Todo el repo |
| **Orquestador** | Integración final, enlaces de menú, docs y `version.md` | `version.md`, `docs/producto/*`, `plans/plan-fase-0-2026-12.md`, enlaces en `MenuLateral` cuando termine CSP | Archivos en curso de subagentes |

**Regla:** si un subagente necesita un cambio en un archivo que no es propio, lo informa en su entrega y no lo edita; el orquestador lo integra al final (o lo deriva al subagente responsable). Cada ola se cierra con revisión, corrección de hallazgos, suites verdes y documentación en `version.md`/plan.

---

## 16. Registro de ejecución

- **2026-12-22 — Cierre de olas técnicas de Fase 0 (0.1, 0.3, 0.4, 0.5, 0.6, 0.7) + código de 0.2.**
  - **0.1** identidad/landing/SEO base: `f711407`.
  - **0.5 y 0.6** precio de grano + importación: `3eddb9f` (junto con CSP self-host y mejoras concurrentes).
  - **0.4** cierre compartible + marca del asesor: `7622b7b`.
  - **0.3** PWA offline + sincronización idempotente: `13f5922`.
  - **0.7** onboarding + límites Plan Gratuito: `f822555`.
  - **0.2 código** (API keys por licencia, grants RLS por tabla, health check, CSP/self-host, hardening, appsettings ignorados): commits `22c4122`, `e99fe4b`, `eae47e1`, `91be1a9`, `b5a4b6e`, `f72d343`, `539de42` (implementados por el agente concurrente y revisados).
  - **Pendiente exclusivamente del owner/operación (no bloquea la validación técnica):**
    - 0.1: dominio `rindecampo.com.ar` (NIC.ar), marca INPI, handles, WhatsApp/Resend y Search Console/Bing, revisión legal.
    - 0.2: P0.1 rotación/purga de secretos históricos y key ring, staging/HTTPS/RLS/backups/restore probados, monitoreo/alertas, UAT con evidencia, script SuperAdmin sobre datos reales, MFA/reset/pentest (P2).
    - 0.8: 15–20 entrevistas, 5–10 design partners, costos por tenant y precios finales.
    - 0.9: deploy staging/producción, UAT firmada, gate go/no-go a Fase 1.
  - **Deuda técnica documentada (no bloqueante para beta controlada):** comparativa de campos con margen configurado; idempotencia multi-instancia de importación (índice único/transacción SQL); XLSX primera hoja sin fórmulas; KML/GeoJSON polígonos simples; foto opcional offline; prueba manual en celular real; lock de límites por proceso y carrera residual en `CampaniaController.Update`; flujo de pago/upgrade (Fase 1); satélite/IA sin flag de plan.
  - **Verificación técnica final (pre-validación externa):** build 0 errores (advertencias preexistentes de nullable/analyzers); unitarios **2071/2071**; integración SQL/RLS **99/99**; JS **397/397**; typecheck y `security-static.spec.ts` 6/6; cobertura 100% del código nuevo/modificado de cada ola.
  - **Validación externa final (agente independiente, solo lectura), 1.ª pasada:** confirmó suites verdes y detectó 2 altos + medios/bajos (cola offline borrada por `Clear-Site-Data` en login; `CampaniaController.Update` permitía cambiar estado/FechaFin; lotes en campaña no activa; margen ausente en PDF de cierre/resumen compartido; errores DB de sync como 400; PWA instalada sin offline; marca en plan gratuito; SEO/`llms.txt`/`/ia`; zip bomb XLSX; `Cancelada`; ciclo multi-lote; labels de margen; `CoordenadasPoligono`; roles marca; `DateTime.Now`; N+1; fecha/filtro offline; URL base; inconsistencias doc). **Todos corregidos** y cubiertos con tests (`6134d88`).
  - **Verificación post-1.ª pasada:** build 0 errores (advertencias preexistentes); unitarios **2144/2144**; integración SQL/RLS **100/100**; JS **422/422**; typecheck y `security-static.spec.ts` 6/6; cobertura 100% del código nuevo/modificado; `LandingPageTests` ampliado para SEO/`/ia`/privacidad.
  - **2.ª pasada de validación externa:** confirmó las correcciones y detectó 1 alto residual (fuga de datos offline entre cuentas al iniciar sesión sin logout y abrir `/Offline/Index` sin conexión/error transitorio), 1 medio (PWA con `start_url=/Offline/Index` sin navegación al panel) y 2 bajos (docs/comentarios desactualizados; hardening de marca fail-closed). **Todos corregidos**: cookie `rindecampo_offline_identity` fijada por login/`Offline/Index`/`Offline/Datos` y eliminada en logout; `_Layout` + `layout.js` comparan identidad efectiva y limpian; `offline.js` fail-closed y limpia si la cookie es de otra identidad; `start_url=/Home/Index` + enlace Volver al panel; `CierreCampaniaService`/`MarcaAsesorService` fail-closed.
  - **Verificación final post-2.ª pasada:** build 0 errores (advertencias preexistentes); unitarios **2162/2162**; integración SQL/RLS **100/100**; JS **435/435**; typecheck y `security-static.spec.ts` 6/6; cobertura Node 100% líneas/ramas/funciones de `offline.js` y código nuevo de `layout.js`; cobertura C# 100% de `OfflineIdentityCookie` y métodos modificados de cierre/marca.
  - **3.ª pasada de validación externa (commit `e117a87`):** **apto para cerrar** — residuales resueltos, sin regresiones ni bloqueantes nuevos en tenancy/seguridad/CSRF/XSS/CSP/EF/SQL; suites reales build 0 errores (advertencias preexistentes), unitarios **2162/2162**, integración **100/100**, JS **435/435**, typecheck y `security-static` 6/6; cobertura 100% en `OfflineIdentityCookie`, `offline.js`, métodos modificados de cierre/marca y (tras limpieza menor) `OfflineController` 100% líneas/ramas.
  - **Siguiente paso:** cierre técnico de Fase 0 completado; solo quedan pendientes del owner/operación (0.1 externo, 0.2 operación/UAT, 0.8 comercial, 0.9 gate).

### Registro anterior de olas

- **2026-12-22 — Ola 0.5 + 0.6 implementada, revisada y verificada.**
  - Subagentes backend en paralelo para 0.5 y 0.6 con propiedad exclusiva de archivos; revisión independiente con `agroform-reviewer` (2 hallazgos altos, 3 medios y 3 bajos) corregidos por los subagentes y vueltos a verificar.
  - Integración del orquestador: enlaces en `MenuLateral` para `/PrecioGrano/Index` y `/Importacion/Index`; aviso de margen/sin precio en `reporteCampos.js` y ayuda en `Views/Reporte/Campo.cshtml`.
  - Documentación completa en `docs/producto/implementacion-fase-0-2026-12-22.md`.
  - Verificación final: build **0 errores** (advertencias preexistentes de nullable/analyzers); unitarios **1488/1488**; integración **61/61**; JS **154/154**; typecheck/list OK; `security-static.spec.ts` **6/6**; cobertura **100% líneas/ramas** en el código nuevo/modificado de 0.5 y 0.6 (corrida final focalizada: 157 tests).
  - Deuda documentada: comparativa de campos con margen configurado; idempotencia multi-instancia de importación (índice único SQL); XLSX primera hoja sin fórmulas; KML/GeoJSON polígonos simples; sin DDL/deploy/commit.
  - Próximas sub-etapas: 0.3 (PWA offline), 0.4 (PDF compartible + marca), 0.7 (onboarding/límites), 0.2 (P0.1/UAT/staging), 0.8 (validación comercial) y 0.9 (gate).
